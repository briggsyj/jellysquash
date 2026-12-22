using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.Jellysquash.Rules;

/// <summary>One row's values in a preset.</summary>
/// <param name="Kind">Row.</param>
/// <param name="MaxWidth">Max width; height follows the shape.</param>
/// <param name="ShrinkOverKb">Shrink if over, in KB.</param>
public sealed record PresetRow(ArtworkKind Kind, int MaxWidth, int ShrinkOverKb);

/// <summary>A named set of artwork limits for the largest screen most people watch on.</summary>
/// <param name="Name">Name shown on the page.</param>
/// <param name="Quality">Quality for every row.</param>
/// <param name="Rows">Values per row.</param>
public sealed record Preset(string Name, int Quality, IReadOnlyList<PresetRow> Rows)
{
    /// <summary>Gets the row values for a kind.</summary>
    /// <param name="kind">Row.</param>
    /// <returns>The values.</returns>
    public PresetRow For(ArtworkKind kind) => Rows.First(r => r.Kind == kind);
}

/// <summary>
/// The built-in presets. Sizes allow for clients that show artwork large, such as Kodi:
/// a poster fills the screen height and a backdrop fills the screen. 4K is the default,
/// because it removes the least detail.
/// </summary>
public static class Presets
{
    /// <summary>Name of the default preset.</summary>
    public const string DefaultName = "4K";

    // Width and KB per row, for Low-end, Mobile, 1080p, 1440p and 4K.
    private static readonly (ArtworkKind Kind, int[] Width, int[] Kb)[] _table =
    [
        (ArtworkKind.PrimaryVideo, [240, 600, 800, 1000, 1400], [20, 100, 150, 200, 390]),
        (ArtworkKind.PrimaryEpisode, [480, 960, 1280, 1280, 1920], [35, 100, 150, 150, 340]),
        (ArtworkKind.PrimaryPerson, [200, 400, 500, 600, 800], [15, 50, 60, 80, 140]),
        (ArtworkKind.PrimaryMusic, [300, 600, 800, 1000, 1400], [30, 100, 150, 200, 390]),
        (ArtworkKind.Art, [300, 500, 600, 800, 1000], [30, 80, 100, 150, 230]),
        (ArtworkKind.Backdrop, [720, 1280, 1920, 2560, 3840], [55, 200, 350, 500, 1100]),
        (ArtworkKind.Banner, [400, 760, 1000, 1000, 1500], [35, 80, 150, 150, 340]),
        (ArtworkKind.Logo, [300, 500, 600, 800, 1200], [35, 80, 100, 150, 340]),
        (ArtworkKind.Thumb, [480, 960, 1280, 1280, 1920], [35, 100, 150, 150, 340]),
        (ArtworkKind.Disc, [300, 500, 600, 800, 1000], [35, 120, 180, 250, 390]),
        (ArtworkKind.Box, [240, 600, 800, 1000, 1400], [25, 150, 220, 300, 590]),
        (ArtworkKind.BoxRear, [240, 600, 800, 1000, 1400], [25, 150, 220, 300, 590]),
        (ArtworkKind.Screenshot, [480, 960, 1280, 1280, 1920], [40, 120, 200, 200, 450]),
        (ArtworkKind.Menu, [480, 960, 1280, 1280, 1920], [40, 120, 200, 200, 450]),
        (ArtworkKind.Chapter, [320, 480, 640, 640, 960], [25, 80, 150, 150, 280]),
    ];

    private static readonly string[] _names = ["Low-end", "Mobile", "1080p", "1440p", "4K"];

    // Low-end is for old, slow clients: much smaller files at a slightly lower quality.
    private static readonly int[] _quality = [60, KindInfo.DefaultQuality, KindInfo.DefaultQuality, KindInfo.DefaultQuality, KindInfo.DefaultQuality];

    /// <summary>Gets the presets, smallest first.</summary>
    public static IReadOnlyList<Preset> All { get; } = _names
        .Select((name, i) => new Preset(name, _quality[i], _table.Select(t => new PresetRow(t.Kind, t.Width[i], t.Kb[i])).ToList()))
        .ToList();

    /// <summary>Gets the default preset.</summary>
    public static Preset Default => ByName(DefaultName)!;

    /// <summary>Finds a preset by name.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The preset, or <c>null</c>.</returns>
    public static Preset? ByName(string name) => All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
}
