using System;
using System.IO;

namespace Jellyfin.Plugin.Jellysquash.Library;

/// <summary>
/// Decides which images can be downloaded again: only those Jellyfin keeps in its own
/// metadata folder. Artwork stored next to the media files is the user's own or is read
/// back from there by Jellyfin, so it is left alone.
/// </summary>
public class RedownloadScope
{
    private readonly Func<string> _metadataFolder;

    /// <summary>
    /// Initializes a new instance of the <see cref="RedownloadScope"/> class.
    /// </summary>
    /// <param name="metadataFolder">Returns Jellyfin's metadata folder.</param>
    public RedownloadScope(Func<string> metadataFolder)
    {
        _metadataFolder = metadataFolder;
    }

    /// <summary>Checks whether an image can be downloaded again.</summary>
    /// <param name="path">Image path.</param>
    /// <returns><c>true</c> when it is in Jellyfin's metadata folder.</returns>
    public bool Covers(string path)
    {
        var folder = _metadataFolder();
        if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(path))
        {
            return false;
        }

        var root = Path.GetFullPath(folder);
        if (!root.EndsWith(Path.DirectorySeparatorChar))
        {
            root += Path.DirectorySeparatorChar;
        }

        return Path.GetFullPath(path).StartsWith(root, StringComparison.Ordinal);
    }
}
