using Jellyfin.Plugin.Jellysquash.Rules;

namespace Jellyfin.Plugin.Jellysquash.Imaging;

/// <summary>The result for one image.</summary>
public enum FileOutcome
{
    /// <summary>Replaced with a smaller or converted file.</summary>
    Optimised,

    /// <summary>Scan only: would be optimised.</summary>
    WouldOptimise,

    /// <summary>Inside its box, in its format and under its target: left alone.</summary>
    WithinLimits,

    /// <summary>The new file would not be smaller (or not by enough): original kept.</summary>
    NotSmaller,

    /// <summary>Unchanged since it was last checked with the same settings: not opened.</summary>
    Unchanged,

    /// <summary>Format that cannot be read and written (GIF, SVG...).</summary>
    Unsupported,

    /// <summary>A path that is skipped (#recycle, temp files).</summary>
    Excluded,

    /// <summary>Another worker is processing the same file right now.</summary>
    Busy,

    /// <summary>Could not be read, decoded or written.</summary>
    Failed,
}

/// <summary>
/// What happened to one image.
/// </summary>
/// <param name="Image">The image.</param>
/// <param name="Outcome">Outcome.</param>
/// <param name="Width">Original width (0 if unknown).</param>
/// <param name="Height">Original height (0 if unknown).</param>
/// <param name="OriginalBytes">Original size in bytes (0 if unknown).</param>
/// <param name="NewWidth">New or target width.</param>
/// <param name="NewHeight">New or target height.</param>
/// <param name="NewBytes">New size in bytes, or the estimate for a scan.</param>
/// <param name="Error">Error message when failed.</param>
public sealed record FileResult(
    ArtworkImage Image,
    FileOutcome Outcome,
    int Width = 0,
    int Height = 0,
    long OriginalBytes = 0,
    int NewWidth = 0,
    int NewHeight = 0,
    long NewBytes = 0,
    string? Error = null)
{
    /// <summary>Gets the file path (before any rename).</summary>
    public string Path => Image.Path;

    /// <summary>Gets the row.</summary>
    public ArtworkKind Kind => Image.Kind;

    /// <summary>Gets the new path when the format changed, otherwise <c>null</c>.</summary>
    public string? NewPath { get; init; }

    /// <summary>Gets the web address Jellyfin downloaded the original from, when known.</summary>
    public string? SourceUrl { get; init; }

    /// <summary>Gets the output format, when known.</summary>
    public OutputFormat? NewFormat { get; init; }

    /// <summary>Gets a value indicating whether the file kept is still over its "Shrink if over" size.</summary>
    public bool OverTarget { get; init; }

    /// <summary>Gets the "Shrink if over" size in bytes.</summary>
    public long TargetBytes { get; init; }

    /// <summary>Gets a value indicating whether the file was replaced.</summary>
    public bool Replaced => Outcome == FileOutcome.Optimised;

    /// <summary>Gets a value indicating whether the image failed.</summary>
    public bool IsFailure => Outcome == FileOutcome.Failed;

    /// <summary>Gets a value indicating whether the image should be listed under Needs attention.</summary>
    public bool NeedsAttention => IsFailure || OverTarget;

    /// <summary>Gets the path of the file now in use.</summary>
    public string CurrentPath => NewPath ?? Path;

    /// <summary>Gets the size of the file now in use.</summary>
    public long CurrentBytes => Replaced ? NewBytes : OriginalBytes;
}
