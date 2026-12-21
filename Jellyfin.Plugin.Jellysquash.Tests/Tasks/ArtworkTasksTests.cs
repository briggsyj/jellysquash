using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Library;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Tasks;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Tasks;

public sealed class ArtworkTasksTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly PluginConfiguration _config = new();
    private readonly List<BaseItem> _items = [];
    private readonly ArtworkOptimiser _optimiser;
    private readonly ArtworkRunner _runner;
    private readonly ScanReportStore _store;
    private string _poster = string.Empty;
    private string _logo = string.Empty;
    private string _small = string.Empty;
    private string _corrupt = string.Empty;

    public ArtworkTasksTests()
    {
        var library = Substitute.For<ILibraryManager>();
        library.GetItemList(Arg.Any<InternalItemsQuery>()).Returns(call =>
        {
            var q = call.Arg<InternalItemsQuery>();
            var source = q.IncludeItemTypes.Contains(BaseItemKind.Person) ? new List<BaseItem>() : _items;
            return source.Skip(q.StartIndex ?? 0).Take(q.Limit ?? int.MaxValue).ToList();
        });
        library.GetCount(Arg.Any<InternalItemsQuery>()).Returns(call =>
            call.Arg<InternalItemsQuery>().IncludeItemTypes.Contains(BaseItemKind.Person) ? 0 : _items.Count);

        _optimiser = new ArtworkOptimiser(() => _config, NullLogger<ArtworkOptimiser>.Instance);
        _runner = new ArtworkRunner(new ArtworkEnumerator(library));
        _store = new ScanReportStore(() => Path.Combine(_dir.Path, "data"));
    }

    public void Dispose() => _dir.Dispose();

    private void BuildLibrary()
    {
        var movieDir = Directory.CreateDirectory(Path.Combine(_dir.Path, "Movies", "Ray Gunn (2026)")).FullName;
        _poster = TestImages.Write(movieDir, "folder.jpg", TestImages.Jpeg(2000, 3000));
        _logo = TestImages.Write(movieDir, "logo.png", TestImages.Png(1600, 620, alpha: true));
        _small = TestImages.Write(movieDir, "landscape.jpg", TestImages.Jpeg(1280, 720));
        _corrupt = TestImages.Write(movieDir, "banner.jpg", [1, 2, 3, 4, 5]);
        _items.Add(new Movie
        {
            ImageInfos =
            [
                new ItemImageInfo { Path = _poster, Type = ImageType.Primary },
                new ItemImageInfo { Path = _logo, Type = ImageType.Logo },
                new ItemImageInfo { Path = _small, Type = ImageType.Thumb },
                new ItemImageInfo { Path = _corrupt, Type = ImageType.Banner },
            ],
        });
    }

    private static Dictionary<string, (byte[] Bytes, DateTime Mtime)> Snapshot(string dir) =>
        Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "data" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .ToDictionary(f => f, f => (File.ReadAllBytes(f), File.GetLastWriteTimeUtc(f)));

    [Fact]
    public async Task Scan_reports_oversized_images_and_changes_nothing()
    {
        BuildLibrary();
        var before = Snapshot(_dir.Path);
        var task = new ScanArtworkTask(_runner, _optimiser, _store, () => _config, NullLogger<ScanArtworkTask>.Instance);
        var progress = new List<double>();

        await task.ExecuteAsync(new SyncProgress(progress.Add), CancellationToken.None);

        var after = Snapshot(_dir.Path);
        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        foreach (var (path, state) in before)
        {
            Assert.Equal(state.Bytes, after[path].Bytes);
            Assert.Equal(state.Mtime, after[path].Mtime);
        }

        var report = _store.Load()!;
        Assert.False(report.Cancelled);
        Assert.Equal(4, report.Checked);
        Assert.Equal(2, report.Oversized);
        Assert.Equal(1, report.Failed);
        Assert.Equal(new FileInfo(_poster).Length + new FileInfo(_logo).Length, report.Bytes);
        Assert.True(report.EstimatedBytes < report.Bytes);
        Assert.Equal(1, report.Categories[ImageCategory.Poster].Count);
        Assert.Equal(1, report.Categories[ImageCategory.Logo].Count);
        Assert.Equal(new[] { _poster, _logo }.OrderByDescending(p => new FileInfo(p).Length), report.Entries.Select(e => e.Path));
        Assert.Equal(100, progress[^1]);
        Assert.Empty(task.GetDefaultTriggers());
    }

    [Fact]
    public async Task Cancelled_scan_saves_partial_report()
    {
        BuildLibrary();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var task = new ScanArtworkTask(_runner, _optimiser, _store, () => _config, NullLogger<ScanArtworkTask>.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task.ExecuteAsync(new SyncProgress(_ => { }), cts.Token));

        Assert.True(_store.Load()!.Cancelled);
    }

    [Fact]
    public async Task Optimise_resizes_oversized_skips_rest_and_counts_failures()
    {
        BuildLibrary();
        var smallBytes = File.ReadAllBytes(_small);
        var task = new OptimiseArtworkTask(_runner, _optimiser, () => _config, NullLogger<OptimiseArtworkTask>.Instance);

        await task.ExecuteAsync(new SyncProgress(_ => { }), CancellationToken.None);

        var summary = task.LastSummary!;
        Assert.Equal((4, 2, 1, 1), (summary.Checked, summary.Resized, summary.Skipped, summary.Failed));
        Assert.Equal(smallBytes, File.ReadAllBytes(_small));
        using (var codec = TestImages.Open(_poster))
        {
            Assert.Equal(1000, codec.Info.Width);
        }

        // Second run: nothing left to do.
        await task.ExecuteAsync(new SyncProgress(_ => { }), CancellationToken.None);
        Assert.Equal(0, task.LastSummary!.Resized);
        Assert.Empty(task.GetDefaultTriggers());
    }

    [Fact]
    public async Task Runner_turns_unexpected_errors_into_failures()
    {
        BuildLibrary();
        var results = new List<FileResult>();

        await _runner.RunAsync((image, _) => throw new ArgumentException("boom"), results.Add, 1, new SyncProgress(_ => { }), CancellationToken.None);

        Assert.Equal(4, results.Count);
        Assert.All(results, r => Assert.Equal(FileOutcome.Failed, r.Outcome));
    }

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
