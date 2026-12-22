using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Library;
using Jellyfin.Plugin.Jellysquash.Reporting;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Tasks;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Tasks;

public sealed class RedownloadTaskTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly TestLibrary _library = new();
    private readonly FakeRecords _records = new();
    private PluginConfiguration _config = TestConfig.WithPreset("1080p");

    public void Dispose() => _dir.Dispose();

    private string Folder => Path.Combine(_dir.Path, "data");

    private sealed class FakeRefresher(Action<BaseItem, IReadOnlyList<ImageType>> onRefresh, Action<string>? onSave = null) : IImageRefresher
    {
        public List<IReadOnlyList<ImageType>> Calls { get; } = [];

        public List<(ImageType Type, int? Index, string Url)> Saves { get; } = [];

        public Task SaveFromUrlAsync(BaseItem item, ImageType type, int? index, string url, CancellationToken cancellationToken)
        {
            Saves.Add((type, index, url));
            if (onSave is null)
            {
                throw new System.Net.Http.HttpRequestException("404");
            }

            onSave(url);
            return Task.CompletedTask;
        }

        public Task RefreshImagesAsync(BaseItem item, IReadOnlyList<ImageType> types, CancellationToken cancellationToken)
        {
            Calls.Add(types);
            onRefresh(item, types);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Shrunk_artwork_is_downloaded_again_and_optimised_to_the_new_limits()
    {
        var movieDir = Directory.CreateDirectory(Path.Combine(_dir.Path, "Movies", "Ray Gunn (2026)")).FullName;
        var backdrop = TestImages.Write(movieDir, "backdrop.jpg", TestImages.Jpeg(3840, 2160, noise: 0));
        var poster = TestImages.Write(movieDir, "poster.jpg", TestImages.Jpeg(800, 1200, noise: 0));
        var movie = new Movie
        {
            Id = Guid.NewGuid(),
            Name = "Ray Gunn",
            ImageInfos =
            [
                new ItemImageInfo { Path = backdrop, Type = ImageType.Backdrop },
                new ItemImageInfo { Path = poster, Type = ImageType.Primary },
            ],
        };
        _library.Items.Add(movie);

        var optimiser = new ArtworkOptimiser(() => _config, _records, NullLogger<ArtworkOptimiser>.Instance);
        var shrunk = new ShrunkFiles(() => Folder);
        var activity = new ActivityStore(() => Folder);

        // At 1080p the backdrop is shrunk to 1920 wide. The poster (already small) is recorded as an old image at a known limit.
        var first = optimiser.Optimise(new ArtworkImage(backdrop, ArtworkKind.Backdrop, movie.Id, movie.Name), CancellationToken.None);
        Assert.Equal((FileOutcome.Optimised, 1920), (first.Outcome, first.NewWidth));
        shrunk.Record(first, optimiser.RuleFor(ArtworkKind.Backdrop));
        var posterCheck = optimiser.Examine(new ArtworkImage(poster, ArtworkKind.PrimaryVideo, movie.Id, movie.Name));
        _config = new PluginConfiguration();
        shrunk.Record(posterCheck, new PluginConfiguration().GetRule(ArtworkKind.PrimaryVideo));
        Assert.Equal(2, shrunk.Candidates(_config).Count);
        Assert.Empty(RedownloadArtworkTask.Candidates(shrunk, new RedownloadScope(() => "/elsewhere"), _config));

        // The provider sends a new 4K backdrop, and the same poster as before.
        var refresher = new FakeRefresher((item, types) => File.WriteAllBytes(backdrop, TestImages.Jpeg(3840, 2160, noise: 0)));
        var report = new RedownloadReportStore(() => Folder);
        var task = new RedownloadArtworkTask(_library.Manager, refresher, optimiser, new CheckedFiles(() => Folder), activity, shrunk, report, new RedownloadScope(() => _dir.Path), () => _config, NullLogger<RedownloadArtworkTask>.Instance);

        await task.ExecuteAsync(new SyncProgress(_ => { }), CancellationToken.None);

        var call = Assert.Single(refresher.Calls);
        Assert.Equal([ImageType.Primary, ImageType.Backdrop], call.Order());
        var result = report.Load()!;
        Assert.Equal((2, 1, 1, 0), (result.Requested, result.Replaced, result.Kept, result.Failed));

        // The new backdrop was optimised to the 4K limit, and nothing is offered again.
        using (var codec = TestImages.Open(backdrop)) { Assert.Equal(3840, codec.Info.Width); }
        Assert.Empty(shrunk.Candidates(_config));
        Assert.True(task.IsHidden);
        Assert.Equal(ImageType.Primary, RedownloadArtworkTask.ImageTypeOf(ArtworkKind.PrimaryPerson));
        Assert.Null(RedownloadArtworkTask.ImageTypeOf(ArtworkKind.Chapter));
    }

    [Fact]
    public async Task The_exact_original_is_downloaded_from_its_recorded_address()
    {
        var movieDir = Directory.CreateDirectory(Path.Combine(_dir.Path, "metadata", "ab")).FullName;
        var original = TestImages.Jpeg(3840, 2160, noise: 0);
        var backdrop = TestImages.Write(movieDir, "backdrop.jpg", original);
        var movie = new Movie { Id = Guid.NewGuid(), Name = "Ray Gunn", ImageInfos = [new ItemImageInfo { Path = backdrop, Type = ImageType.Backdrop }] };
        _library.Items.Add(movie);

        // Jellyfin downloaded the backdrop; it is then shrunk at 1080p.
        var downloads = new Jellyfin.Plugin.Jellysquash.Sources.RecentDownloads();
        downloads.Add("https://image.tmdb.org/t/p/original/ray.jpg", original);
        var optimiser = new ArtworkOptimiser(() => _config, _records, NullLogger<ArtworkOptimiser>.Instance, downloads);
        var shrunk = new ShrunkFiles(() => Folder);
        var first = optimiser.Optimise(new ArtworkImage(backdrop, ArtworkKind.Backdrop, movie.Id, movie.Name), CancellationToken.None);
        Assert.Equal("https://image.tmdb.org/t/p/original/ray.jpg", first.SourceUrl);
        shrunk.Record(first, optimiser.RuleFor(ArtworkKind.Backdrop));
        shrunk.Flush();

        // After a restart, at 4K: the same address is used, and the providers are not asked.
        _config = new PluginConfiguration();
        shrunk = new ShrunkFiles(() => Folder);
        var refresher = new FakeRefresher((_, _) => throw new InvalidOperationException("providers not expected"), _ => File.WriteAllBytes(backdrop, original));
        var report = new RedownloadReportStore(() => Folder);
        var task = new RedownloadArtworkTask(_library.Manager, refresher, optimiser, new CheckedFiles(() => Folder), new ActivityStore(() => Folder), shrunk, report, new RedownloadScope(() => _dir.Path), () => _config, NullLogger<RedownloadArtworkTask>.Instance);

        await task.ExecuteAsync(new SyncProgress(_ => { }), CancellationToken.None);

        Assert.Equal((ImageType.Backdrop, (int?)0, "https://image.tmdb.org/t/p/original/ray.jpg"), Assert.Single(refresher.Saves));
        Assert.Empty(refresher.Calls);
        var result = report.Load()!;
        Assert.Equal((1, 1, 1), (result.Requested, result.Replaced, result.Exact));
    }

    [Fact]
    public async Task A_failed_original_address_falls_back_to_the_providers()
    {
        var movieDir = Directory.CreateDirectory(Path.Combine(_dir.Path, "metadata", "cd")).FullName;
        var original = TestImages.Jpeg(3840, 2160, noise: 0);
        var backdrop = TestImages.Write(movieDir, "backdrop.jpg", original);
        var movie = new Movie { Id = Guid.NewGuid(), Name = "Ray Gunn", ImageInfos = [new ItemImageInfo { Path = backdrop, Type = ImageType.Backdrop }] };
        _library.Items.Add(movie);
        var downloads = new Jellyfin.Plugin.Jellysquash.Sources.RecentDownloads();
        downloads.Add("https://example.org/gone.jpg", original);
        var optimiser = new ArtworkOptimiser(() => _config, _records, NullLogger<ArtworkOptimiser>.Instance, downloads);
        var shrunk = new ShrunkFiles(() => Folder);
        shrunk.Record(optimiser.Optimise(new ArtworkImage(backdrop, ArtworkKind.Backdrop, movie.Id, movie.Name), CancellationToken.None), optimiser.RuleFor(ArtworkKind.Backdrop));

        _config = new PluginConfiguration();
        var refresher = new FakeRefresher((_, _) => File.WriteAllBytes(backdrop, original));
        var report = new RedownloadReportStore(() => Folder);
        var task = new RedownloadArtworkTask(_library.Manager, refresher, optimiser, new CheckedFiles(() => Folder), new ActivityStore(() => Folder), shrunk, report, new RedownloadScope(() => _dir.Path), () => _config, NullLogger<RedownloadArtworkTask>.Instance);

        await task.ExecuteAsync(new SyncProgress(_ => { }), CancellationToken.None);

        Assert.Single(refresher.Saves);
        Assert.Equal([ImageType.Backdrop], Assert.Single(refresher.Calls));
        Assert.Equal((1, 0), (report.Load()!.Replaced, report.Load()!.Exact));
    }

    [Fact]
    public void Only_images_in_the_metadata_folder_can_be_downloaded_again()
    {
        var scope = new RedownloadScope(() => "/config/metadata");
        Assert.True(scope.Covers("/config/metadata/library/ab/abc/backdrop.jpg"));
        Assert.False(scope.Covers("/media/Movies/Ray Gunn (2026)/backdrop.jpg"));
        Assert.False(scope.Covers("/config/metadata-old/x.jpg"));
    }
}
