using System;
using System.Linq;
using Jellyfin.Plugin.Jellysquash.Rules;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Jellysquash.Configuration;

/// <summary>
/// Jellysquash settings (design D1). Rows are stored as an array so XML loading replaces, not appends.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Largest allowed size, in pixels.</summary>
    public const int MaxSize = 16384;

    /// <summary>Default for "Never shrink below (%)".</summary>
    public const int DefaultMinScalePercent = 75;

    /// <summary>Default for "Replace only if smaller by (%)".</summary>
    public const int DefaultMinSavingPercent = 10;

    /// <summary>Gets or sets the rows. Missing or invalid rows fall back to their defaults.</summary>
    public ArtworkRule[] Rules { get; set; } = KindInfo.All.Select(ArtworkRule.DefaultFor).ToArray();

    /// <summary>Gets or sets a value indicating whether new artwork is optimised automatically.</summary>
    public bool AutoOptimise { get; set; } = true;

    /// <summary>Gets or sets how many images manual runs process at the same time; 0 means automatic.</summary>
    public int ImagesAtOnce { get; set; }

    /// <summary>Gets or sets "Never shrink below (%)".</summary>
    public int MinScalePercent { get; set; } = DefaultMinScalePercent;

    /// <summary>Gets or sets "Replace only if smaller by (%)".</summary>
    public int MinSavingPercent { get; set; } = DefaultMinSavingPercent;

    /// <summary>Gets the automatic number of images at once: 1 per 2 CPU cores, at least 1.</summary>
    public static int AutomaticImagesAtOnce => Math.Max(1, Environment.ProcessorCount / 2);

    /// <summary>Gets the number of images manual runs process at the same time.</summary>
    public int EffectiveImagesAtOnce => ImagesAtOnce is >= 1 and <= 64 ? ImagesAtOnce : AutomaticImagesAtOnce;

    /// <summary>
    /// Gets the effective rule for a row, with any invalid value replaced by its default.
    /// </summary>
    /// <param name="kind">The row.</param>
    /// <returns>The rule.</returns>
    public SizingRule GetRule(ArtworkKind kind)
    {
        var info = KindInfo.For(kind);
        var d = ArtworkRule.DefaultFor(info);
        var saved = Rules?.FirstOrDefault(r => r is not null && r.Kind == kind) ?? d;

        var format = info.Formats.Contains(saved.Format) ? saved.Format : d.Format;
        var width = saved.MaxWidth is >= 0 and <= MaxSize ? saved.MaxWidth : d.MaxWidth;
        var height = saved.MaxHeight is >= 0 and <= MaxSize ? saved.MaxHeight : d.MaxHeight;
        var quality = saved.Quality is >= 1 and <= 100 ? saved.Quality : d.Quality;
        var shrinkKb = saved.ShrinkOverKb is >= 1 and <= 1_000_000 ? saved.ShrinkOverKb : d.ShrinkOverKb;
        var (boxWidth, boxHeight) = SizePlanner.Box(info, width, height);

        return new SizingRule(
            kind,
            format,
            boxWidth,
            boxHeight,
            quality,
            shrinkKb * 1024L,
            MinScalePercent is >= 10 and <= 100 ? MinScalePercent : DefaultMinScalePercent,
            MinSavingPercent is >= 0 and <= 90 ? MinSavingPercent : DefaultMinSavingPercent);
    }
}
