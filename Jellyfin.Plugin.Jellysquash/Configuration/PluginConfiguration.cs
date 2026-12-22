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

    /// <summary>Settings layout version this file was last migrated to.</summary>
    public const int CurrentConfigVersion = 3;

    /// <summary>
    /// Gets or sets the settings layout version. 0 for files saved by 0.2 or earlier.
    /// </summary>
    public int ConfigVersion { get; set; }

    /// <summary>
    /// Brings older settings up to date. Untouched 0.2 defaults (the 1440p preset) move to the
    /// 4K default; any other values are left alone. Runs once per settings file.
    /// </summary>
    /// <returns><c>true</c> when the settings changed and should be saved.</returns>
    public bool Migrate()
    {
        if (ConfigVersion >= CurrentConfigVersion)
        {
            return false;
        }

        if (Matches(Presets.ByName("1440p")!))
        {
            Rules = Rules.Select(r => r is null ? r! : ApplyPreset(r, Presets.Default)).ToArray();
        }

        ConfigVersion = CurrentConfigVersion;
        return true;
    }

    /// <summary>Checks whether every row's size, quality and limit equal a preset's.</summary>
    /// <param name="preset">The preset.</param>
    /// <returns><c>true</c> when they all match.</returns>
    public bool Matches(Preset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        return KindInfo.All.All(info =>
        {
            var rule = Rules?.FirstOrDefault(r => r is not null && r.Kind == info.Kind);
            var row = preset.For(info.Kind);
            return rule is not null && rule.MaxWidth == row.MaxWidth && rule.MaxHeight == 0 && rule.Quality == preset.Quality && rule.ShrinkOverKb == row.ShrinkOverKb;
        });
    }

    private static ArtworkRule ApplyPreset(ArtworkRule rule, Preset preset)
    {
        var row = preset.For(rule.Kind);
        return new ArtworkRule { Kind = rule.Kind, Format = rule.Format, MaxWidth = row.MaxWidth, MaxHeight = 0, Quality = preset.Quality, ShrinkOverKb = row.ShrinkOverKb };
    }

    /// <summary>Gets one hash of every setting that changes what optimising produces.</summary>
    /// <returns>The hash text.</returns>
    public string SettingsHash() => string.Join('|', KindInfo.All.Select(k => GetRule(k.Kind).Hash));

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
