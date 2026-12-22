using Jellyfin.Plugin.Jellysquash.Rules;

namespace Jellyfin.Plugin.Jellysquash.Configuration;

/// <summary>
/// The saved settings of one row. A size of 0 means empty: it follows the row's shape, or has no limit.
/// </summary>
public class ArtworkRule
{
    /// <summary>Gets or sets the row.</summary>
    public ArtworkKind Kind { get; set; }

    /// <summary>Gets or sets the output format.</summary>
    public OutputFormat Format { get; set; }

    /// <summary>Gets or sets the max width, or 0 for empty.</summary>
    public int MaxWidth { get; set; }

    /// <summary>Gets or sets the max height, or 0 for empty.</summary>
    public int MaxHeight { get; set; }

    /// <summary>Gets or sets the quality (1-100).</summary>
    public int Quality { get; set; } = KindInfo.DefaultQuality;

    /// <summary>Gets or sets the "Shrink if over" size in KB.</summary>
    public int ShrinkOverKb { get; set; }

    /// <summary>The default settings of a row.</summary>
    /// <param name="info">The row.</param>
    /// <returns>Its defaults.</returns>
    public static ArtworkRule DefaultFor(KindInfo info)
    {
        System.ArgumentNullException.ThrowIfNull(info);
        return new()
        {
            Kind = info.Kind,
            Format = info.DefaultFormat,
            MaxWidth = info.MaxWidth,
            MaxHeight = 0,
            Quality = KindInfo.DefaultQuality,
            ShrinkOverKb = info.ShrinkOverKb,
        };
    }
}
