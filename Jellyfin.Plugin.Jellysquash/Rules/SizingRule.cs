namespace Jellyfin.Plugin.Jellysquash.Rules;

/// <summary>
/// The effective settings for one row, after defaults and ratios are applied.
/// </summary>
/// <param name="Kind">The row.</param>
/// <param name="Format">Output format.</param>
/// <param name="BoxWidth">Max width, or 0 for no limit.</param>
/// <param name="BoxHeight">Max height, or 0 for no limit.</param>
/// <param name="Quality">Quality for lossy formats (1-100).</param>
/// <param name="ShrinkOverBytes">Files over this size are resized smaller.</param>
/// <param name="MinScalePercent">Never shrink below this share of the fitted size.</param>
/// <param name="MinSavingPercent">A same-size re-encode must save at least this much.</param>
public sealed record SizingRule(
    ArtworkKind Kind,
    OutputFormat Format,
    int BoxWidth,
    int BoxHeight,
    int Quality,
    long ShrinkOverBytes,
    int MinScalePercent,
    int MinSavingPercent)
{
    /// <summary>Gets a value indicating whether WebP is saved lossless for this row.</summary>
    public bool LosslessWebp => KindInfo.For(Kind).LosslessWebp;

    /// <summary>Gets a short hash of everything that affects results, for skipping unchanged files.</summary>
    public string Hash => System.FormattableString.Invariant($"{(int)Format}:{BoxWidth}x{BoxHeight}:q{Quality}:{ShrinkOverBytes}:{MinScalePercent}:{MinSavingPercent}:v2");
}
