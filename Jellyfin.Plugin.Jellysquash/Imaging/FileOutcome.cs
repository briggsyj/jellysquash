using Jellyfin.Plugin.Jellysquash.Rules;

namespace Jellyfin.Plugin.Jellysquash.Imaging;

/// <summary>The result for one image.</summary>
public enum FileOutcome
{
    /// <summary>Replaced with a smaller, resized file.</summary>
    Resized,

    /// <summary>Replaced with a smaller, re-compressed file at the same size.</summary>
    Recompressed,

    /// <summary>Scan only: would be resized.</summary>
    WouldResize,

    /// <summary>Already within limits.</summary>
    WithinLimits,

    /// <summary>The new file would not be smaller (or not by enough).</summary>
    NotSmaller,

    /// <summary>Format that cannot be read and written (GIF, SVG...).</summary>
    Unsupported,

    /// <summary>Type that is never optimised, or a path that is skipped (#recycle).</summary>
    Excluded,

    /// <summary>Another worker is processing the same file right now.</summary>
    Busy,

    /// <summary>Could not be read, decoded or written.</summary>
    Failed,
}

/// <summary>
/// What happened to one image.
/// </summary>
/// <param name="Path">File path.</param>
/// <param name="Category">Rule category.</param>
/// <param name="Outcome">Outcome.</param>
/// <param name="Width">Original width (0 if unknown).</param>
/// <param name="Height">Original height (0 if unknown).</param>
/// <param name="OriginalBytes">Original size in bytes (0 if unknown).</param>
/// <param name="NewWidth">New or target width.</param>
/// <param name="NewHeight">New or target height.</param>
/// <param name="NewBytes">New size in bytes, or the estimate for a scan.</param>
/// <param name="Error">Error message when failed.</param>
public sealed record FileResult(
    string Path,
    ImageCategory Category,
    FileOutcome Outcome,
    int Width = 0,
    int Height = 0,
    long OriginalBytes = 0,
    int NewWidth = 0,
    int NewHeight = 0,
    long NewBytes = 0,
    string? Error = null)
{
    /// <summary>Gets a value indicating whether the file was replaced.</summary>
    public bool Replaced => Outcome is FileOutcome.Resized or FileOutcome.Recompressed;

    /// <summary>Gets a value indicating whether the image failed.</summary>
    public bool IsFailure => Outcome == FileOutcome.Failed;
}
