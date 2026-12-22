using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Jellysquash.AutoOptimise;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Reporting;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.AutoOptimise;

public sealed class AutoOptimiseTests : IDisposable
{
    private static readonly DateTime Modified = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    private readonly TempDir _dir = new();
    private readonly PluginConfiguration _config = TestConfig.WithPreset();
    private readonly ILibraryManager _library = Substitute.For<ILibraryManager>();
    private readonly ActivityStore _activity;

    public AutoOptimiseTests()
    {
        _activity = new ActivityStore(() => Path.Combine(_dir.Path, "data"));
    }

    public void Dispose() => _dir.Dispose();

    private AutoOptimiseService Service() => new(
        _library,
        new ArtworkOptimiser(() => _config, new FakeRecords(), NullLogger<ArtworkOptimiser>.Instance),
        new CheckedFiles(() => Path.Combine(_dir.Path, "data")),
        _activity,
        new ShrunkFiles(() => Path.Combine(_dir.Path, "data")),
        () => _config,
        NullLogger<AutoOptimiseService>.Instance);

    private Movie MovieWith(string path, ImageType type = ImageType.Primary) =>
        new() { ImageInfos = [new ItemImageInfo { Path = path, Type = type }] };

    private void Raise(BaseItem item, ItemUpdateType reason) =>
        _library.ItemUpdated += NSubstitute.Raise.Event<EventHandler<ItemChangeEventArgs>>(_library, new ItemChangeEventArgs { Item = item, UpdateReason = reason });

    private static async Task WaitFor(Func<bool> condition)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), "timed out");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task New_poster_is_optimised_in_background_with_a_new_date()
    {
        var path = TestImages.Write(_dir.Path, "folder.jpg", TestImages.Jpeg(2000, 3000, noise: 8));
        var small = TestImages.Write(_dir.Path, "landscape.jpg", TestImages.Jpeg(1280, 720, quality: 70, noise: 4));
        var smallBytes = File.ReadAllBytes(small);
        using var service = Service();
        await service.StartAsync(CancellationToken.None);

        var item = new Movie
        {
            ImageInfos =
            [
                new ItemImageInfo { Path = path, Type = ImageType.Primary },
                new ItemImageInfo { Path = small, Type = ImageType.Thumb },
            ],
        };
        Raise(item, ItemUpdateType.MetadataDownload | ItemUpdateType.ImageUpdate);

        await WaitFor(() => { using var c = SkiaSharp.SKCodec.Create(path); return c?.Info.Width == 1000; });
        await service.StopAsync(CancellationToken.None);
        Assert.True(File.GetLastWriteTimeUtc(path) > Modified, "a new date gives the image a new tag");
        Assert.Equal(smallBytes, File.ReadAllBytes(small));

        // Shown in Recent activity and counted in Saved so far.
        var activity = _activity.Snapshot();
        Assert.Equal(1, activity.ImagesOptimised);
        Assert.True(activity.BytesSaved > 0);
        var entry = Assert.Single(activity.Recent);
        Assert.Equal((path, ProcessedBy.Automatic), (entry.Path, entry.Source));
        Assert.True(File.Exists(Path.Combine(_dir.Path, "data", ActivityStore.FileName)));
    }

    [Fact]
    public async Task Non_image_updates_are_ignored()
    {
        var path = TestImages.Write(_dir.Path, "folder.jpg", TestImages.Jpeg(2000, 3000, noise: 8));
        using var service = Service();
        service.OnItemUpdated(_library, new ItemChangeEventArgs { Item = MovieWith(path), UpdateReason = ItemUpdateType.MetadataEdit });
        Assert.Equal(0, service.Queue.PendingCount);
        await Task.CompletedTask;
    }

    [Fact]
    public void Switched_off_ignores_image_updates()
    {
        _config.AutoOptimise = false;
        var path = TestImages.Write(_dir.Path, "folder.jpg", TestImages.Jpeg(2000, 3000, noise: 8));
        using var service = Service();

        service.OnItemUpdated(_library, new ItemChangeEventArgs { Item = MovieWith(path), UpdateReason = ItemUpdateType.ImageUpdate });

        Assert.Equal(0, service.Queue.PendingCount);
    }

    [Fact]
    public void Jellysquash_own_record_updates_are_not_queued()
    {
        var path = TestImages.Write(_dir.Path, "folder.jpg", TestImages.Jpeg(2000, 3000, noise: 8));
        using var service = Service();

        using (Jellyfin.Plugin.Jellysquash.Library.SelfUpdate.Begin())
        {
            service.OnItemUpdated(_library, new ItemChangeEventArgs { Item = MovieWith(path), UpdateReason = ItemUpdateType.ImageUpdate });
        }

        Assert.Equal(0, service.Queue.PendingCount);
        Assert.False(Jellyfin.Plugin.Jellysquash.Library.SelfUpdate.Active);
    }

    [Fact]
    public void Same_image_is_queued_once()
    {
        var calls = 0;
        var queue = new OptimiseQueue((i, _) => { calls++; return new FileResult(i, FileOutcome.WithinLimits); }, null, NullLogger.Instance);
        var image = new ArtworkImage("/m/folder.jpg", ArtworkKind.PrimaryVideo);

        Assert.True(queue.Enqueue(image));
        Assert.False(queue.Enqueue(image));
        Assert.Equal(1, queue.PendingCount);
    }

    [Fact]
    public async Task Handler_returns_immediately_while_worker_is_busy_and_order_is_kept()
    {
        using var gate = new SemaphoreSlim(0);
        var processed = new ConcurrentQueue<string>();
        var queue = new OptimiseQueue(
            (i, token) =>
            {
                gate.Wait(token);
                processed.Enqueue(i.Path);
                return new FileResult(i, FileOutcome.WithinLimits);
            },
            null,
            NullLogger.Instance);
        using var cts = new CancellationTokenSource();
        var worker = Task.Run(() => queue.RunAsync(cts.Token));

        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 5000; i++)
        {
            queue.Enqueue(new ArtworkImage($"/m/{i}.jpg", ArtworkKind.PrimaryVideo));
        }

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), $"enqueue took {sw.Elapsed}");
        gate.Release(5000);
        await WaitFor(() => processed.Count == 5000);
        Assert.Equal("/m/0.jpg", processed.ToArray()[0]);
        Assert.Equal("/m/4999.jpg", processed.ToArray()[^1]);
        await cts.CancelAsync();
        await worker;
    }

    [Fact]
    public async Task Stop_leaves_no_temp_file()
    {
        for (var i = 0; i < 5; i++)
        {
            TestImages.Write(_dir.Path, $"{i}.jpg", TestImages.Jpeg(2000, 3000, seed: i, noise: 8));
        }

        using var service = Service();
        await service.StartAsync(CancellationToken.None);
        for (var i = 0; i < 5; i++)
        {
            service.OnItemUpdated(_library, new ItemChangeEventArgs { Item = MovieWith(Path.Combine(_dir.Path, $"{i}.jpg")), UpdateReason = ItemUpdateType.ImageUpdate });
        }

        await service.StopAsync(CancellationToken.None);

        Assert.Empty(Directory.GetFiles(_dir.Path, "*" + PathRules.TempSuffix));
        foreach (var file in Directory.GetFiles(_dir.Path, "*.jpg"))
        {
            using var codec = TestImages.Open(file); // every file is a complete image
            Assert.True(codec.Info.Width is 2000 or 1000);
        }
    }

    [Fact]
    public void Handler_never_throws()
    {
        using var service = Service();
        var broken = Substitute.For<BaseItem>();
        broken.ImageInfos.Returns(_ => throw new InvalidOperationException("db gone"));

        service.OnItemUpdated(_library, new ItemChangeEventArgs { Item = broken, UpdateReason = ItemUpdateType.ImageUpdate });
    }
}
