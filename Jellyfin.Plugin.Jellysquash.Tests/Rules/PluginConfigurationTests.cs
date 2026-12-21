using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Rules;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Rules;

public class PluginConfigurationTests
{
    [Theory]
    [InlineData(ImageCategory.Poster, 1000, 1500, 85, 0)]
    [InlineData(ImageCategory.Wide, 1280, 720, 85, 0)]
    [InlineData(ImageCategory.Person, 800, 1200, 85, 0)]
    [InlineData(ImageCategory.Square, 1000, 1000, 85, 0)]
    [InlineData(ImageCategory.Logo, 800, 0, 85, 0)]
    [InlineData(ImageCategory.Backdrop, 3840, 2160, 80, 20)]
    [InlineData(ImageCategory.Banner, 1000, 0, 85, 0)]
    public void Defaults_match_handoff(ImageCategory category, int w, int h, int q, int saving)
    {
        var rule = new PluginConfiguration().GetRule(category);
        Assert.Equal(new SizingRule(category, w, h, q, saving), rule);
    }

    [Fact]
    public void Excluded_has_no_rule()
    {
        Assert.Null(new PluginConfiguration().GetRule(ImageCategory.Excluded));
    }

    [Fact]
    public void Auto_optimise_on_and_parallelism_two_by_default()
    {
        var config = new PluginConfiguration();
        Assert.True(config.AutoOptimise);
        Assert.Equal(2, config.EffectiveParallelism);
    }

    [Fact]
    public void Edited_values_are_used()
    {
        var config = new PluginConfiguration { PosterMaxWidth = 800, PosterMaxHeight = 1200, PosterQuality = 70 };
        Assert.Equal(new SizingRule(ImageCategory.Poster, 800, 1200, 70), config.GetRule(ImageCategory.Poster));
    }

    [Theory]
    [InlineData(0, 101, 0)]
    [InlineData(-5, 0, 100)]
    [InlineData(20000, -1, 150)]
    public void Out_of_range_values_fall_back_to_defaults(int size, int quality, int saving)
    {
        var config = new PluginConfiguration
        {
            PosterMaxWidth = size,
            PosterQuality = quality,
            BackdropMaxHeight = size,
            BackdropMinSavingPercent = saving,
            MaxParallelism = 9,
        };

        Assert.Equal(new SizingRule(ImageCategory.Poster, 1000, 1500, 85), config.GetRule(ImageCategory.Poster));
        Assert.Equal(new SizingRule(ImageCategory.Backdrop, 3840, 2160, 80, 20), config.GetRule(ImageCategory.Backdrop));
        Assert.Equal(2, config.EffectiveParallelism);
    }
}
