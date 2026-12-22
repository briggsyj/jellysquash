using System.Linq;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Rules;
using MediaBrowser.Model.Entities;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Rules;

public class RulesTests
{
    [Theory]
    [InlineData(ImageType.Primary, BaseItemKind.Movie, ArtworkKind.PrimaryVideo)]
    [InlineData(ImageType.Primary, BaseItemKind.Series, ArtworkKind.PrimaryVideo)]
    [InlineData(ImageType.Primary, BaseItemKind.Season, ArtworkKind.PrimaryVideo)]
    [InlineData(ImageType.Primary, BaseItemKind.Episode, ArtworkKind.PrimaryEpisode)]
    [InlineData(ImageType.Primary, BaseItemKind.Person, ArtworkKind.PrimaryPerson)]
    [InlineData(ImageType.Primary, BaseItemKind.MusicAlbum, ArtworkKind.PrimaryMusic)]
    [InlineData(ImageType.Primary, BaseItemKind.MusicArtist, ArtworkKind.PrimaryMusic)]
    [InlineData(ImageType.Primary, BaseItemKind.Audio, ArtworkKind.PrimaryMusic)]
    [InlineData(ImageType.Art, BaseItemKind.Movie, ArtworkKind.Art)]
    [InlineData(ImageType.Backdrop, BaseItemKind.Series, ArtworkKind.Backdrop)]
    [InlineData(ImageType.Banner, BaseItemKind.Series, ArtworkKind.Banner)]
    [InlineData(ImageType.Logo, BaseItemKind.Movie, ArtworkKind.Logo)]
    [InlineData(ImageType.Thumb, BaseItemKind.Episode, ArtworkKind.Thumb)]
    [InlineData(ImageType.Disc, BaseItemKind.MusicAlbum, ArtworkKind.Disc)]
    [InlineData(ImageType.Box, BaseItemKind.Movie, ArtworkKind.Box)]
    [InlineData(ImageType.BoxRear, BaseItemKind.Movie, ArtworkKind.BoxRear)]
    [InlineData(ImageType.Screenshot, BaseItemKind.Movie, ArtworkKind.Screenshot)]
    [InlineData(ImageType.Menu, BaseItemKind.Movie, ArtworkKind.Menu)]
    [InlineData(ImageType.Chapter, BaseItemKind.Movie, ArtworkKind.Chapter)]
    public void Classifies_by_type_and_item(ImageType type, BaseItemKind item, ArtworkKind expected)
    {
        Assert.Equal(expected, KindClassifier.Classify(type, item));
    }

    [Fact]
    public void Profile_images_are_never_covered()
    {
        Assert.Null(KindClassifier.Classify(ImageType.Profile, BaseItemKind.Person));
    }

    [Fact]
    public void Every_kind_has_one_row()
    {
        var kinds = System.Enum.GetValues<ArtworkKind>();
        Assert.Equal(kinds.Order(), KindInfo.All.Select(k => k.Kind).Order());
    }

    [Theory]
    [InlineData(ArtworkKind.PrimaryVideo, OutputFormat.Jpeg, 1400, 2100, 390)]
    [InlineData(ArtworkKind.PrimaryEpisode, OutputFormat.Jpeg, 1920, 1080, 340)]
    [InlineData(ArtworkKind.PrimaryPerson, OutputFormat.Jpeg, 800, 1200, 140)]
    [InlineData(ArtworkKind.PrimaryMusic, OutputFormat.Jpeg, 1400, 1400, 390)]
    [InlineData(ArtworkKind.Art, OutputFormat.Webp, 1000, 0, 230)]
    [InlineData(ArtworkKind.Backdrop, OutputFormat.Jpeg, 3840, 2160, 1100)]
    [InlineData(ArtworkKind.Banner, OutputFormat.Jpeg, 1500, 0, 340)]
    [InlineData(ArtworkKind.Logo, OutputFormat.Webp, 1200, 0, 340)]
    [InlineData(ArtworkKind.Thumb, OutputFormat.Jpeg, 1920, 1080, 340)]
    [InlineData(ArtworkKind.Disc, OutputFormat.Webp, 1000, 1000, 390)]
    [InlineData(ArtworkKind.Box, OutputFormat.Jpeg, 1400, 0, 590)]
    [InlineData(ArtworkKind.BoxRear, OutputFormat.Jpeg, 1400, 0, 590)]
    [InlineData(ArtworkKind.Screenshot, OutputFormat.Jpeg, 1920, 0, 450)]
    [InlineData(ArtworkKind.Menu, OutputFormat.Jpeg, 1920, 0, 450)]
    [InlineData(ArtworkKind.Chapter, OutputFormat.Jpeg, 960, 0, 280)]
    public void Defaults_match_the_design(ArtworkKind kind, OutputFormat format, int width, int height, int kb)
    {
        var rule = new PluginConfiguration().GetRule(kind);
        Assert.Equal((format, width, height, 70, kb * 1024L, 75, 10), (rule.Format, rule.BoxWidth, rule.BoxHeight, rule.Quality, rule.ShrinkOverBytes, rule.MinScalePercent, rule.MinSavingPercent));
    }

    [Fact]
    public void Transparent_rows_only_allow_webp_and_png()
    {
        foreach (var kind in new[] { ArtworkKind.Art, ArtworkKind.Logo, ArtworkKind.Disc })
        {
            Assert.Equal([OutputFormat.Webp, OutputFormat.Png], KindInfo.For(kind).Formats);
        }

        var config = new PluginConfiguration();
        config.Rules.First(r => r.Kind == ArtworkKind.Logo).Format = OutputFormat.Jpeg;
        Assert.Equal(OutputFormat.Webp, config.GetRule(ArtworkKind.Logo).Format);
    }

    [Fact]
    public void Height_only_derives_width_from_ratio()
    {
        var config = new PluginConfiguration();
        var row = config.Rules.First(r => r.Kind == ArtworkKind.Backdrop);
        row.MaxWidth = 0;
        row.MaxHeight = 1080;
        var rule = config.GetRule(ArtworkKind.Backdrop);
        Assert.Equal((1920, 1080), (rule.BoxWidth, rule.BoxHeight));
    }

    [Fact]
    public void Both_sides_set_are_used_as_is()
    {
        var config = new PluginConfiguration();
        var row = config.Rules.First(r => r.Kind == ArtworkKind.PrimaryVideo);
        row.MaxWidth = 800;
        row.MaxHeight = 1000;
        var rule = config.GetRule(ArtworkKind.PrimaryVideo);
        Assert.Equal((800, 1000), (rule.BoxWidth, rule.BoxHeight));
    }

    [Fact]
    public void Invalid_values_fall_back_to_defaults()
    {
        var config = new PluginConfiguration { MinScalePercent = 0, MinSavingPercent = 99 };
        var row = config.Rules.First(r => r.Kind == ArtworkKind.PrimaryVideo);
        row.Quality = 150;
        row.MaxWidth = -5;
        row.ShrinkOverKb = 0;
        var rule = config.GetRule(ArtworkKind.PrimaryVideo);
        Assert.Equal((70, 1400, 2100, 390 * 1024L, 75, 10), (rule.Quality, rule.BoxWidth, rule.BoxHeight, rule.ShrinkOverBytes, rule.MinScalePercent, rule.MinSavingPercent));
    }

    [Fact]
    public void Missing_rows_use_defaults()
    {
        var config = new PluginConfiguration { Rules = [] };
        Assert.Equal(3840, config.GetRule(ArtworkKind.Backdrop).BoxWidth);
    }

    [Fact]
    public void Images_at_once_defaults_to_one_per_two_cores()
    {
        var expected = System.Math.Max(1, System.Environment.ProcessorCount / 2);
        Assert.Equal(expected, new PluginConfiguration().EffectiveImagesAtOnce);
        Assert.Equal(3, new PluginConfiguration { ImagesAtOnce = 3 }.EffectiveImagesAtOnce);
    }

    [Fact]
    public void Settings_hash_changes_with_settings()
    {
        var config = new PluginConfiguration();
        var before = config.GetRule(ArtworkKind.PrimaryVideo).Hash;
        config.Rules.First(r => r.Kind == ArtworkKind.PrimaryVideo).MaxWidth = 800;
        Assert.NotEqual(before, config.GetRule(ArtworkKind.PrimaryVideo).Hash);
    }

    [Fact]
    public void Fit_keeps_shape_and_never_enlarges()
    {
        Assert.Equal((1000, 1500), SizePlanner.Fit(1000, 1500, 2000, 3000));
        Assert.Equal((800, 600), SizePlanner.Fit(800, 0, 1600, 1200));
        Assert.Equal((500, 750), SizePlanner.Fit(1000, 1500, 500, 750));
        Assert.Equal((1000, 1000), SizePlanner.Fit(1000, 1500, 1000, 1000));
        Assert.Equal((3000, 3000), SizePlanner.Fit(0, 0, 3000, 3000));
    }

    [Fact]
    public void Shrink_steps_are_big_and_stop_at_the_floor()
    {
        var floor = SizePlanner.Floor(2560, 1440, 75);
        Assert.Equal((1920, 1080), floor);

        // 900 KB for a 500 KB target: one big step, not small nibbles.
        var first = SizePlanner.NextShrink(2560, 1440, 900, 500, floor, 1)!.Value;
        Assert.InRange(first.Width, 1920, 1850 + 200);
        Assert.True(first.Width < 2560 * 0.8);

        // The last attempt goes straight to the floor.
        Assert.Equal(floor, SizePlanner.NextShrink(2200, 1238, 600, 500, floor, 3));

        // Never below the floor, and no step once there or under target.
        Assert.Equal(floor, SizePlanner.NextShrink(2560, 1440, 5000, 500, floor, 1));
        Assert.Null(SizePlanner.NextShrink(1920, 1080, 900, 500, floor, 2));
        Assert.Null(SizePlanner.NextShrink(2560, 1440, 400, 500, floor, 1));
    }

    [Fact]
    public void Replace_rules()
    {
        Assert.True(SizePlanner.ShouldReplace(true, 10, 1000, 990));
        Assert.True(SizePlanner.ShouldReplace(true, 10, 1000, 1000));
        Assert.False(SizePlanner.ShouldReplace(true, 10, 1000, 1001));
        Assert.False(SizePlanner.ShouldReplace(false, 10, 1000, 950));
        Assert.True(SizePlanner.ShouldReplace(false, 10, 1000, 900));
    }
}
