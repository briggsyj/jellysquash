using System;
using System.IO;

namespace Jellyfin.Plugin.Jellysquash.Imaging;

/// <summary>
/// Path conventions: Synology recycle bins and the plugin's own temp files.
/// </summary>
public static class PathRules
{
    /// <summary>Suffix of temporary files written during a safe replace.</summary>
    public const string TempSuffix = ".jellysquash.tmp";

    /// <summary>Whether a path is inside a Synology <c>#recycle</c> folder.</summary>
    /// <param name="path">The path.</param>
    /// <returns><c>true</c> if it should be skipped.</returns>
    public static bool IsInRecycleBin(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        foreach (var segment in path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment.Equals("#recycle", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a path is one of the plugin's temp files.</summary>
    /// <param name="path">The path.</param>
    /// <returns><c>true</c> for a temp file.</returns>
    public static bool IsTempFile(string path) => path.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The temp file used when replacing <paramref name="path"/>.</summary>
    /// <param name="path">The image path.</param>
    /// <returns>A hidden file in the same folder.</returns>
    public static string TempPathFor(string path)
    {
        var dir = Path.GetDirectoryName(path) ?? ".";
        return Path.Combine(dir, "." + Path.GetFileName(path) + TempSuffix);
    }

    /// <summary>Whether a path points at a remote image rather than a local file.</summary>
    /// <param name="path">The path.</param>
    /// <returns><c>true</c> for http(s) URLs.</returns>
    public static bool IsRemote(string path) => path.StartsWith("http", StringComparison.OrdinalIgnoreCase);
}
