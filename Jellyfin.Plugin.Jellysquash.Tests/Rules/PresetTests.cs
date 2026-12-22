using System.Linq;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Rules;

public class PresetTests
{
    [Fact]
    public void Every_preset_covers_every_row_and_grows_with_the_screen()
    {
        foreach (var preset in Presets.All)
        {
            Assert.Equal(KindInfo.All.Select(k => k.Kind).Order(), preset.Rows.Select(r => r.Kind).Order());
            Assert.Equal(preset.Name == "Low-end" ? 60 : 70, preset.Quality);
        }

        foreach (var kind in KindInfo.All.Select(k => k.Kind))
        {
            var widths = Presets.All.Select(p => p.For(kind).MaxWidth).ToList();
            Assert.Equal(widths.Order(), widths);
        }
    }

    [Fact]
    public void Low_end_is_the_smallest_preset_with_360px_posters()
    {
        var lowEnd = Presets.All[0];
        Assert.Equal("Low-end", lowEnd.Name);
        Assert.Equal(240, lowEnd.For(ArtworkKind.PrimaryVideo).MaxWidth);
        Assert.Equal(720, lowEnd.For(ArtworkKind.Backdrop).MaxWidth);
        Assert.True(TestConfig.WithPreset("Low-end").Matches(lowEnd));
    }

    [Fact]
    public void Defaults_are_the_4k_preset_and_posters_nearly_fill_a_4k_screen_height()
    {
        var config = new PluginConfiguration();
        Assert.Empty(KindInfo.All.Where(k => config.GetRule(k.Kind).BoxWidth != Presets.Default.For(k.Kind).MaxWidth || config.GetRule(k.Kind).ShrinkOverBytes != Presets.Default.For(k.Kind).ShrinkOverKb * 1024L).Select(k => k.Kind));
        Assert.True(config.Matches(Presets.Default));
        Assert.Equal("4K", Presets.Default.Name);
        Assert.True(Presets.Default.For(ArtworkKind.PrimaryVideo).MaxWidth >= 1400);
        Assert.Equal(3840, Presets.Default.For(ArtworkKind.Backdrop).MaxWidth);
    }

    [Fact]
    public void Untouched_02_defaults_move_to_4k_once()
    {
        var config = TestConfig.WithPreset("1440p");
        config.Rules.First(r => r.Kind == ArtworkKind.Logo).Format = OutputFormat.Png;
        Assert.True(config.Migrate());
        Assert.True(config.Matches(Presets.Default));
        Assert.Equal(OutputFormat.Png, config.Rules.First(r => r.Kind == ArtworkKind.Logo).Format);
        Assert.Equal(PluginConfiguration.CurrentConfigVersion, config.ConfigVersion);
        Assert.False(config.Migrate());

        // Someone who picks 1440p later keeps it.
        var later = TestConfig.WithPreset("1440p");
        later.ConfigVersion = PluginConfiguration.CurrentConfigVersion;
        Assert.False(later.Migrate());
        Assert.True(later.Matches(Presets.ByName("1440p")!));
    }

    [Fact]
    public void Custom_values_are_left_alone()
    {
        var config = TestConfig.WithPreset("1440p");
        config.Rules.First(r => r.Kind == ArtworkKind.Backdrop).ShrinkOverKb = 600;
        Assert.True(config.Migrate());
        Assert.Equal(2560, config.GetRule(ArtworkKind.Backdrop).BoxWidth);
        Assert.Equal(600 * 1024L, config.GetRule(ArtworkKind.Backdrop).ShrinkOverBytes);
    }
}
