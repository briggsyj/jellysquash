using System;
using System.Linq;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Library;
using Jellyfin.Plugin.Jellysquash.Reporting;
using MediaBrowser.Controller.Chapters;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.Jellysquash.Attention;

/// <summary>Finds the library image behind a Needs attention entry.</summary>
public interface IArtworkLocator
{
    /// <summary>Finds the image.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The image, with what is needed to update Jellyfin's record.</returns>
    ArtworkImage Locate(AttentionEntry entry);
}

/// <summary>Looks the image up on its item, for the chapter number of chapter images.</summary>
public class ArtworkLocator : IArtworkLocator
{
    private readonly ILibraryManager _libraryManager;
    private readonly IChapterManager _chapterManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ArtworkLocator"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="chapterManager">Chapter manager.</param>
    public ArtworkLocator(ILibraryManager libraryManager, IChapterManager chapterManager)
    {
        _libraryManager = libraryManager;
        _chapterManager = chapterManager;
    }

    /// <inheritdoc />
    public ArtworkImage Locate(AttentionEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var found = entry.ItemId != Guid.Empty && _libraryManager.GetItemById(entry.ItemId) is { } item
            ? ArtworkEnumerator.ImagesOf(item, _chapterManager).FirstOrDefault(i => string.Equals(i.Path, entry.Path, StringComparison.Ordinal))
            : null;
        return found ?? new ArtworkImage(entry.Path, entry.Kind, entry.ItemId, entry.ItemName);
    }
}
