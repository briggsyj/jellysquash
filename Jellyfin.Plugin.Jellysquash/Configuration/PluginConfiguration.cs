using System;
using Jellyfin.Plugin.Jellysquash.Rules;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Jellysquash.Configuration;

/// <summary>
/// Jellysquash settings. Defaults follow docs/handoff.md section 3.
/// Properties are flat so the settings page can bind them by name.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Smallest allowed size limit, in pixels.</summary>
    public const int MinSize = 1;

    /// <summary>Largest allowed size limit, in pixels.</summary>
    public const int MaxSize = 16384;

    /// <summary>Gets or sets the poster maximum width.</summary>
    public int PosterMaxWidth { get; set; } = 1000;

    /// <summary>Gets or sets the poster maximum height.</summary>
    public int PosterMaxHeight { get; set; } = 1500;

    /// <summary>Gets or sets the poster quality.</summary>
    public int PosterQuality { get; set; } = 85;

    /// <summary>Gets or sets the wide image (episode still, thumb) maximum width.</summary>
    public int WideMaxWidth { get; set; } = 1280;

    /// <summary>Gets or sets the wide image maximum height.</summary>
    public int WideMaxHeight { get; set; } = 720;

    /// <summary>Gets or sets the wide image quality.</summary>
    public int WideQuality { get; set; } = 85;

    /// <summary>Gets or sets the person photo maximum width.</summary>
    public int PersonMaxWidth { get; set; } = 800;

    /// <summary>Gets or sets the person photo maximum height.</summary>
    public int PersonMaxHeight { get; set; } = 1200;

    /// <summary>Gets or sets the person photo quality.</summary>
    public int PersonQuality { get; set; } = 85;

    /// <summary>Gets or sets the square image maximum width.</summary>
    public int SquareMaxWidth { get; set; } = 1000;

    /// <summary>Gets or sets the square image maximum height.</summary>
    public int SquareMaxHeight { get; set; } = 1000;

    /// <summary>Gets or sets the square image quality.</summary>
    public int SquareQuality { get; set; } = 85;

    /// <summary>Gets or sets the logo / clear art maximum width (no height limit).</summary>
    public int LogoMaxWidth { get; set; } = 800;

    /// <summary>Gets or sets the quality used for logos stored as JPEG (PNG logos are lossless).</summary>
    public int LogoQuality { get; set; } = 85;

    /// <summary>Gets or sets the backdrop maximum width.</summary>
    public int BackdropMaxWidth { get; set; } = 3840;

    /// <summary>Gets or sets the backdrop maximum height.</summary>
    public int BackdropMaxHeight { get; set; } = 2160;

    /// <summary>Gets or sets the backdrop quality.</summary>
    public int BackdropQuality { get; set; } = 80;

    /// <summary>Gets or sets the minimum saving (percent) to rewrite a backdrop already within limits.</summary>
    public int BackdropMinSavingPercent { get; set; } = 20;

    /// <summary>Gets or sets the banner maximum width (no height limit).</summary>
    public int BannerMaxWidth { get; set; } = 1000;

    /// <summary>Gets or sets the banner quality.</summary>
    public int BannerQuality { get; set; } = 85;

    /// <summary>Gets or sets a value indicating whether new artwork is optimised automatically.</summary>
    public bool AutoOptimise { get; set; } = true;

    /// <summary>Gets or sets how many images the manual tasks process at once (1-2).</summary>
    public int MaxParallelism { get; set; } = 2;

    /// <summary>
    /// Gets the effective rule for a category, with any out-of-range value replaced by its default.
    /// </summary>
    /// <param name="category">The image category.</param>
    /// <returns>The rule, or <c>null</c> for <see cref="ImageCategory.Excluded"/>.</returns>
    public SizingRule? GetRule(ImageCategory category)
    {
        var d = Defaults;
        return category switch
        {
            ImageCategory.Poster => new(category, Size(PosterMaxWidth, d.PosterMaxWidth), Size(PosterMaxHeight, d.PosterMaxHeight), Q(PosterQuality, d.PosterQuality)),
            ImageCategory.Wide => new(category, Size(WideMaxWidth, d.WideMaxWidth), Size(WideMaxHeight, d.WideMaxHeight), Q(WideQuality, d.WideQuality)),
            ImageCategory.Person => new(category, Size(PersonMaxWidth, d.PersonMaxWidth), Size(PersonMaxHeight, d.PersonMaxHeight), Q(PersonQuality, d.PersonQuality)),
            ImageCategory.Square => new(category, Size(SquareMaxWidth, d.SquareMaxWidth), Size(SquareMaxHeight, d.SquareMaxHeight), Q(SquareQuality, d.SquareQuality)),
            ImageCategory.Logo => new(category, Size(LogoMaxWidth, d.LogoMaxWidth), 0, Q(LogoQuality, d.LogoQuality)),
            ImageCategory.Backdrop => new(
                category,
                Size(BackdropMaxWidth, d.BackdropMaxWidth),
                Size(BackdropMaxHeight, d.BackdropMaxHeight),
                Q(BackdropQuality, d.BackdropQuality),
                BackdropMinSavingPercent is >= 1 and <= 99 ? BackdropMinSavingPercent : d.BackdropMinSavingPercent),
            ImageCategory.Banner => new(category, Size(BannerMaxWidth, d.BannerMaxWidth), 0, Q(BannerQuality, d.BannerQuality)),
            _ => null,
        };
    }

    /// <summary>Gets the effective parallelism, clamped to 1-2.</summary>
    public int EffectiveParallelism => Math.Clamp(MaxParallelism, 1, 2);

    private static PluginConfiguration Defaults { get; } = new();

    private static int Size(int value, int fallback) => value is >= MinSize and <= MaxSize ? value : fallback;

    private static int Q(int value, int fallback) => value is >= 1 and <= 100 ? value : fallback;
}
