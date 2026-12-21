using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Rules;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Rules;

public class SizePlannerTests
{
    private static SizingRule Rule(ImageCategory c) => new PluginConfiguration().GetRule(c)!;

    [Fact]
    public void Oversized_poster_fits_box()
    {
        Assert.Equal(new SizePlan(SizeAction.Resize, 1000, 1500), SizePlanner.Plan(Rule(ImageCategory.Poster), 2000, 3000));
    }

    [Fact]
    public void Height_bound_poster()
    {
        // 1000x2000 is limited by height: 750x1500.
        Assert.Equal(new SizePlan(SizeAction.Resize, 750, 1500), SizePlanner.Plan(Rule(ImageCategory.Poster), 1000, 2000));
    }

    [Fact]
    public void Width_only_limit_logo()
    {
        Assert.Equal(new SizePlan(SizeAction.Resize, 800, 310), SizePlanner.Plan(Rule(ImageCategory.Logo), 1600, 620));
    }

    [Fact]
    public void Width_only_limit_ignores_height()
    {
        // A very tall logo within 800 wide is left alone.
        Assert.Equal(SizeAction.Skip, SizePlanner.Plan(Rule(ImageCategory.Logo), 800, 5000).Action);
    }

    [Theory]
    [InlineData(680, 1000)]
    [InlineData(1000, 1500)]
    [InlineData(1, 1)]
    public void Within_limits_is_skipped_never_upscaled(int w, int h)
    {
        Assert.Equal(new SizePlan(SizeAction.Skip, w, h), SizePlanner.Plan(Rule(ImageCategory.Poster), w, h));
    }

    [Fact]
    public void Backdrop_within_4k_is_recompressed()
    {
        Assert.Equal(new SizePlan(SizeAction.Recompress, 3840, 2160), SizePlanner.Plan(Rule(ImageCategory.Backdrop), 3840, 2160));
    }

    [Fact]
    public void Backdrop_over_4k_is_resized()
    {
        Assert.Equal(new SizePlan(SizeAction.Resize, 3840, 2160), SizePlanner.Plan(Rule(ImageCategory.Backdrop), 7680, 4320));
    }

    [Fact]
    public void Extreme_aspect_never_rounds_to_zero()
    {
        var plan = SizePlanner.Plan(Rule(ImageCategory.Wide), 10000, 2);
        Assert.Equal(SizeAction.Resize, plan.Action);
        Assert.Equal(1280, plan.Width);
        Assert.Equal(1, plan.Height);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    public void Invalid_dimensions_are_skipped(int w, int h)
    {
        Assert.Equal(SizeAction.Skip, SizePlanner.Plan(Rule(ImageCategory.Poster), w, h).Action);
    }

    [Theory]
    [InlineData(1000, 999, true)]
    [InlineData(1000, 1000, false)]
    [InlineData(1000, 1200, false)]
    [InlineData(1000, 0, false)]
    public void Resize_replaces_only_when_smaller(long original, long encoded, bool expected)
    {
        var plan = new SizePlan(SizeAction.Resize, 10, 10);
        Assert.Equal(expected, SizePlanner.ShouldReplace(plan, Rule(ImageCategory.Poster), original, encoded));
    }

    [Theory]
    [InlineData(1000, 700, true)] // 30% saving
    [InlineData(1000, 800, false)] // exactly 20%: not more than threshold
    [InlineData(1000, 900, false)] // 10% saving
    public void Backdrop_recompress_needs_threshold(long original, long encoded, bool expected)
    {
        var plan = new SizePlan(SizeAction.Recompress, 3840, 2160);
        Assert.Equal(expected, SizePlanner.ShouldReplace(plan, Rule(ImageCategory.Backdrop), original, encoded));
    }
}
