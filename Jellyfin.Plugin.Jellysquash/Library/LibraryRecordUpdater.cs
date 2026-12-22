using System;
using System.IO;
using System.Linq;
using System.Threading;
using Jellyfin.Plugin.Jellysquash.Imaging;
using MediaBrowser.Controller.Chapters;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.Jellysquash.Library;

/// <summary>
/// Points Jellyfin's item or chapter record at a converted file (design D6).
/// </summary>
public class LibraryRecordUpdater : IArtworkRecordUpdater
{
    private readonly ILibraryManager _libraryManager;
    private readonly IChapterManager _chapterManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="LibraryRecordUpdater"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="chapterManager">Chapter manager.</param>
    public LibraryRecordUpdater(ILibraryManager libraryManager, IChapterManager chapterManager)
    {
        _libraryManager = libraryManager;
        _chapterManager = chapterManager;
    }

    /// <inheritdoc />
    public void UpdatePath(ArtworkImage image, string newPath)
    {
        ArgumentNullException.ThrowIfNull(image);
        var item = _libraryManager.GetItemById(image.ItemId) ?? throw new InvalidOperationException("Item not found");
        var modified = File.GetLastWriteTimeUtc(newPath);

        if (image.ChapterIndex >= 0)
        {
            var chapters = _chapterManager.GetChapters(item.Id).ToList();
            var chapter = image.ChapterIndex < chapters.Count && string.Equals(chapters[image.ChapterIndex].ImagePath, image.Path, StringComparison.Ordinal)
                ? chapters[image.ChapterIndex]
                : chapters.FirstOrDefault(c => string.Equals(c.ImagePath, image.Path, StringComparison.Ordinal))
                  ?? throw new InvalidOperationException("Chapter image not found");
            chapter.ImagePath = newPath;
            chapter.ImageDateModified = modified;
            _chapterManager.SaveChapters(item, chapters);
            return;
        }

        var info = item.ImageInfos.FirstOrDefault(i => string.Equals(i.Path, image.Path, StringComparison.Ordinal))
            ?? throw new InvalidOperationException("Image not found on item");
        info.Path = newPath;
        info.DateModified = modified;
        item.UpdateToRepositoryAsync(ItemUpdateType.ImageUpdate, CancellationToken.None).GetAwaiter().GetResult();
    }
}
