using Jellyfin.Plugin.Jellysquash.Rules;

namespace Jellyfin.Plugin.Jellysquash.Imaging;

/// <summary>An image encoded at a chosen width and quality, not yet saved.</summary>
/// <param name="Width">New width.</param>
/// <param name="Height">New height.</param>
/// <param name="Content">The encoded file.</param>
/// <param name="Format">Its format.</param>
/// <param name="TargetBytes">The row's "Shrink if over" size.</param>
/// <param name="Stamp">Hash of the file it was made from.</param>
/// <param name="OriginalWidth">Width of that file.</param>
/// <param name="OriginalHeight">Height of that file.</param>
/// <param name="OriginalBytes">Size of that file.</param>
/// <param name="Error">Why it could not be made, or <c>null</c>.</param>
public sealed record RecompressAttempt(int Width, int Height, byte[] Content, OutputFormat Format, long TargetBytes, string Stamp, int OriginalWidth, int OriginalHeight, long OriginalBytes, string? Error)
{
    /// <summary>Gets a value indicating whether the file is within the size limit.</summary>
    public bool Met => Error is null && Content.LongLength <= TargetBytes;

    /// <summary>An attempt that could not be made.</summary>
    /// <param name="error">Why.</param>
    /// <returns>The attempt.</returns>
    public static RecompressAttempt Failure(string error) => new(0, 0, [], OutputFormat.Jpeg, 0, string.Empty, 0, 0, 0, error);
}
