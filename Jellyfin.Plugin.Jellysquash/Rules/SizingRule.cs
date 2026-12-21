namespace Jellyfin.Plugin.Jellysquash.Rules;

/// <summary>
/// The limits for one image category.
/// </summary>
/// <param name="Category">The category the rule applies to.</param>
/// <param name="MaxWidth">Maximum width in pixels.</param>
/// <param name="MaxHeight">Maximum height in pixels, or 0 for no height limit.</param>
/// <param name="Quality">Encoder quality (1-100) for lossy formats.</param>
/// <param name="MinSavingPercent">
/// For images already within limits, the minimum saving (percent) that justifies a re-compress;
/// 0 means images within limits are never re-compressed.
/// </param>
public sealed record SizingRule(ImageCategory Category, int MaxWidth, int MaxHeight, int Quality, int MinSavingPercent = 0)
{
    /// <summary>Gets a value indicating whether images within limits may be re-compressed.</summary>
    public bool RecompressWithinLimits => MinSavingPercent > 0;
}
