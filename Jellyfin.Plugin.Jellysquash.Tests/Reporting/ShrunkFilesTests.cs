using System;
using System.IO;
using System.Linq;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Reporting;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Reporting;

public sealed class ShrunkFilesTests : IDisposable
{
    private static readonly Guid _item = Guid.NewGuid();
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private string Folder => Path.Combine(_dir.Path, "data");

    private static FileResult Shrunk(string path, ArtworkKind kind, int w, int h, int nw, int nh) =>
        new(new ArtworkImage(path, kind, _item, "Ray Gunn"), FileOutcome.Optimised, w, h, 1000, nw, nh, 100);

    [Fact]
    public void Images_shrunk_below_larger_limits_are_candidates()
    {
        var small = TestConfig.WithPreset("1080p");
        var shrunk = new ShrunkFiles(() => Folder);
        shrunk.Record(Shrunk("/m/backdrop.jpg", ArtworkKind.Backdrop, 3840, 2160, 1920, 1080), small.GetRule(ArtworkKind.Backdrop));
        shrunk.Record(Shrunk("/m/poster.jpg", ArtworkKind.PrimaryVideo, 1000, 1500, 800, 1200), small.GetRule(ArtworkKind.PrimaryVideo));
        shrunk.Record(Shrunk("/m/chapter.jpg", ArtworkKind.Chapter, 1920, 1080, 640, 360), small.GetRule(ArtworkKind.Chapter));

        Assert.Empty(shrunk.Candidates(small, _ => true));

        var large = new PluginConfiguration();
        var candidates = shrunk.Candidates(large, _ => true);
        Assert.Equal(["/m/backdrop.jpg", "/m/poster.jpg"], candidates.Select(c => c.Path).Order());
        Assert.All(candidates, c => Assert.False(c.Entry.Estimated));

        // The poster's original was only 1000 wide: once it is back at 1000, 4K can't gain anything more.
        shrunk.Record(Shrunk("/m/poster.jpg", ArtworkKind.PrimaryVideo, 1000, 1500, 1000, 1500) with { Outcome = FileOutcome.WithinLimits }, large.GetRule(ArtworkKind.PrimaryVideo));
        shrunk.Forget("/m/poster.jpg");
        shrunk.Record(Shrunk("/m/poster2.jpg", ArtworkKind.PrimaryVideo, 1000, 1500, 950, 1425), large.GetRule(ArtworkKind.PrimaryVideo));
        Assert.Contains("/m/poster2.jpg", shrunk.Candidates(large, _ => true).Select(c => c.Path));
        shrunk.Record(Shrunk("/m/poster3.jpg", ArtworkKind.PrimaryVideo, 1000, 1500, 990, 1485), large.GetRule(ArtworkKind.PrimaryVideo));
        Assert.DoesNotContain("/m/poster3.jpg", shrunk.Candidates(large, _ => true).Select(c => c.Path));
    }

    [Fact]
    public void A_download_that_found_nothing_larger_is_not_offered_again()
    {
        var shrunk = new ShrunkFiles(() => Folder);
        shrunk.Record(Shrunk("/m/backdrop.jpg", ArtworkKind.Backdrop, 3840, 2160, 1920, 1080), TestConfig.WithPreset("1080p").GetRule(ArtworkKind.Backdrop));
        var large = new PluginConfiguration();
        shrunk.MarkTried("/m/backdrop.jpg", large.GetRule(ArtworkKind.Backdrop).BoxWidth);
        Assert.Empty(shrunk.Candidates(large, _ => true));
    }

    [Fact]
    public void Old_images_at_a_known_limit_are_estimated_and_records_survive_a_restart()
    {
        var large = new PluginConfiguration();
        var shrunk = new ShrunkFiles(() => Folder);
        var atLimit = new FileResult(new ArtworkImage("/m/old.jpg", ArtworkKind.Backdrop, _item, "Old"), FileOutcome.WithinLimits, 2560, 1440, 400_000, 2560, 1440, 400_000);
        var odd = new FileResult(new ArtworkImage("/m/odd.jpg", ArtworkKind.Backdrop, _item, "Odd"), FileOutcome.WithinLimits, 2000, 1125, 300_000, 2000, 1125, 300_000);
        shrunk.Record(atLimit, large.GetRule(ArtworkKind.Backdrop));
        shrunk.Record(odd, large.GetRule(ArtworkKind.Backdrop));
        shrunk.Flush();

        var c = Assert.Single(new ShrunkFiles(() => Folder).Candidates(large, _ => true));
        Assert.Equal("/m/old.jpg", c.Path);
        Assert.True(c.Entry.Estimated);
        Assert.Empty(new ShrunkFiles(() => Folder).Candidates(large, _ => false));
    }

    [Fact]
    public void Shrinking_again_keeps_the_first_original_size()
    {
        var shrunk = new ShrunkFiles(() => Folder);
        var config = TestConfig.WithPreset("Mobile");
        shrunk.Record(Shrunk("/m/b.jpg", ArtworkKind.Backdrop, 3840, 2160, 2560, 1440), config.GetRule(ArtworkKind.Backdrop));
        shrunk.Record(Shrunk("/m/b.jpg", ArtworkKind.Backdrop, 2560, 1440, 1280, 720), config.GetRule(ArtworkKind.Backdrop));
        var c = Assert.Single(shrunk.Candidates(new PluginConfiguration(), _ => true));
        Assert.Equal((3840, 1280), (c.Entry.OriginalWidth, c.Entry.Width));
    }
}
