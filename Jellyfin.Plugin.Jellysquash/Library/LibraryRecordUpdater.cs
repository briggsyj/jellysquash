using System;
using System.IO;
using System.Linq;
using System.Threading;
using Jellyfin.Plugin.Jellysquash.Imaging;
using MediaBrowser.Controller.Chapters;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.Jellysquash.Library;

/// <summary>
/// Updates Jellyfin's item or chapter record after a file was replaced: path, date and size.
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
    public void Update(ArtworkImage image, string? newPath, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(image);
        var item = _libraryManager.GetItemById(image.ItemId) ?? throw new InvalidOperationException("Item not found");
        newPath ??= image.Path;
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
            using (SelfUpdate.Begin())
            {
                _chapterManager.SaveChapters(item, chapters);
            }

            return;
        }

        var info = item.ImageInfos.FirstOrDefault(i => string.Equals(i.Path, image.Path, StringComparison.Ordinal))
            ?? throw new InvalidOperationException("Image not found on item");
        info.Path = newPath;
        info.DateModified = modified;
        if (width > 0 && height > 0)
        {
            info.Width = width;
            info.Height = height;
        }

        using (SelfUpdate.Begin())
        {
            item.UpdateToRepositoryAsync(ItemUpdateType.ImageUpdate, CancellationToken.None).GetAwaiter().GetResult();
        }
    }
}
