using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.Jellysquash.Rules;

/// <summary>
/// Fixed facts and defaults for one row (design D1).
/// </summary>
/// <param name="Kind">The row.</param>
/// <param name="Label">Name shown on the settings page.</param>
/// <param name="Description">Short description shown under the name.</param>
/// <param name="RatioWidth">Width part of the row's shape, or 0 when the shape is not fixed.</param>
/// <param name="RatioHeight">Height part of the row's shape, or 0 when the shape is not fixed.</param>
/// <param name="Formats">Formats the row may use, default first.</param>
/// <param name="MaxWidth">Default max width.</param>
/// <param name="ShrinkOverKb">Default "Shrink if over" size in KB.</param>
public sealed record KindInfo(
    ArtworkKind Kind,
    string Label,
    string Description,
    int RatioWidth,
    int RatioHeight,
    IReadOnlyList<OutputFormat> Formats,
    int MaxWidth,
    int ShrinkOverKb)
{
    /// <summary>Default quality for every row.</summary>
    public const int DefaultQuality = 70;

    private static readonly OutputFormat[] _any = [OutputFormat.Jpeg, OutputFormat.Webp, OutputFormat.Png];
    private static readonly OutputFormat[] _transparent = [OutputFormat.Webp, OutputFormat.Png];

    /// <summary>Gets every row, in settings-page order.</summary>
    public static IReadOnlyList<KindInfo> All { get; } =
    [
        new(ArtworkKind.PrimaryVideo, "Primary · Movies, series", "Posters", 2, 3, _any, 1400, 390),
        new(ArtworkKind.PrimaryEpisode, "Primary · Episodes", "Episode stills", 16, 9, _any, 1920, 340),
        new(ArtworkKind.PrimaryPerson, "Primary · People", "Cast and crew photos", 2, 3, _any, 800, 140),
        new(ArtworkKind.PrimaryMusic, "Primary · Music", "Album covers", 1, 1, _any, 1400, 390),
        new(ArtworkKind.Art, "Art", "Clear art", 0, 0, _transparent, 1000, 230),
        new(ArtworkKind.Backdrop, "Backdrop", "Full-screen backgrounds", 16, 9, _any, 3840, 1100),
        new(ArtworkKind.Banner, "Banner", "Wide header strips", 0, 0, _any, 1500, 340),
        new(ArtworkKind.Logo, "Logo", "Title logos", 0, 0, _transparent, 1200, 340),
        new(ArtworkKind.Thumb, "Thumb", "Landscape thumbnails", 16, 9, _any, 1920, 340),
        new(ArtworkKind.Disc, "Disc", "Disc art", 1, 1, _transparent, 1000, 390),
        new(ArtworkKind.Box, "Box", "Box art, front", 0, 0, _any, 1400, 590),
        new(ArtworkKind.BoxRear, "BoxRear", "Box art, back", 0, 0, _any, 1400, 590),
        new(ArtworkKind.Screenshot, "Screenshot", "Screenshots", 0, 0, _any, 1920, 450),
        new(ArtworkKind.Menu, "Menu", "Menu images", 0, 0, _any, 1920, 450),
        new(ArtworkKind.Chapter, "Chapter", "Chapter images", 0, 0, _any, 960, 280),
    ];

    /// <summary>Gets the default format.</summary>
    public OutputFormat DefaultFormat => Formats[0];

    /// <summary>Gets a value indicating whether the row has a fixed shape.</summary>
    public bool HasRatio => RatioWidth > 0 && RatioHeight > 0;

    /// <summary>Gets a value indicating whether WebP is saved lossless for this row (transparent artwork).</summary>
    public bool LosslessWebp => Kind is ArtworkKind.Art or ArtworkKind.Logo or ArtworkKind.Disc;

    /// <summary>Gets the facts for a row.</summary>
    /// <param name="kind">The row.</param>
    /// <returns>Its facts.</returns>
    public static KindInfo For(ArtworkKind kind) => All.First(k => k.Kind == kind);
}
