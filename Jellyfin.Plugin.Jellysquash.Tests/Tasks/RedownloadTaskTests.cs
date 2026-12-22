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

    private sealed class FakeRefresher(Action<BaseItem, IReadOnlyList<ImageType>> onRefresh) : IImageRefresher
    {
        public List<IReadOnlyList<ImageType>> Calls { get; } = [];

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
    public void Only_images_in_the_metadata_folder_can_be_downloaded_again()
    {
        var scope = new RedownloadScope(() => "/config/metadata");
        Assert.True(scope.Covers("/config/metadata/library/ab/abc/backdrop.jpg"));
        Assert.False(scope.Covers("/media/Movies/Ray Gunn (2026)/backdrop.jpg"));
        Assert.False(scope.Covers("/config/metadata-old/x.jpg"));
    }
}
