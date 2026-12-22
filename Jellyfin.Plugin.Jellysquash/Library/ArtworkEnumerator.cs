using System;
using System.Collections.Generic;
using System.Threading;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Rules;
using MediaBrowser.Controller.Chapters;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.Jellysquash.Library;

/// <summary>
/// Lists every local artwork file known to the library, with its settings row.
/// </summary>
public class ArtworkEnumerator
{
    /// <summary>Items fetched per library query.</summary>
    public const int BatchSize = 500;

    private readonly ILibraryManager _libraryManager;
    private readonly IChapterManager _chapterManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ArtworkEnumerator"/> class.
    /// </summary>
    /// <param name="libraryManager">Jellyfin library manager.</param>
    /// <param name="chapterManager">Jellyfin chapter manager.</param>
    public ArtworkEnumerator(ILibraryManager libraryManager, IChapterManager chapterManager)
    {
        _libraryManager = libraryManager;
        _chapterManager = chapterManager;
    }

    /// <summary>Counts the items that will be enumerated (for progress).</summary>
    /// <returns>Number of items.</returns>
    public int CountItems() => _libraryManager.GetCount(ItemsQuery()) + _libraryManager.GetCount(PeopleQuery());

    /// <summary>
    /// Enumerates artwork, one item at a time. Each file is yielded once even if several items share it.
    /// </summary>
    /// <param name="onItemDone">Called after each item, for progress.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The images.</returns>
    public IEnumerable<ArtworkImage> Enumerate(Action? onItemDone, CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in Items(cancellationToken))
        {
            foreach (var image in ImagesOf(item, _chapterManager))
            {
                if (seen.Add(image.Path))
                {
                    yield return image;
                }
            }

            onItemDone?.Invoke();
        }
    }

    /// <summary>Lists library items, then people, in batches.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The items.</returns>
    public IEnumerable<BaseItem> Items(CancellationToken cancellationToken)
    {
        foreach (var query in new[] { ItemsQuery(), PeopleQuery() })
        {
            var start = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                query.StartIndex = start;
                query.Limit = BatchSize;
                var items = _libraryManager.GetItemList(query);
                foreach (var item in items)
                {
                    yield return item;
                }

                if (items.Count < BatchSize)
                {
                    break;
                }

                start += items.Count;
            }
        }
    }

    /// <summary>
    /// The local, optimisable images of one item, and its chapter images when
    /// <paramref name="chapters"/> is given. Remote URLs, recycle-bin paths, temp files
    /// and Profile images are left out.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="chapters">Chapter manager, or <c>null</c> to leave chapters out.</param>
    /// <returns>Its images.</returns>
    public static IEnumerable<ArtworkImage> ImagesOf(BaseItem item, IChapterManager? chapters = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        var itemKind = item.GetBaseItemKind();
        var name = item.Name ?? string.Empty;
        foreach (var info in item.ImageInfos ?? [])
        {
            if (!IsLocal(info.Path) || KindClassifier.Classify(info.Type, itemKind) is not { } kind)
            {
                continue;
            }

            yield return new ArtworkImage(info.Path, kind, item.Id, name);
        }

        if (chapters is null || item is not Video)
        {
            yield break;
        }

        var list = chapters.GetChapters(item.Id);
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].ImagePath is { } chapterPath && IsLocal(chapterPath))
            {
                yield return new ArtworkImage(chapterPath, ArtworkKind.Chapter, item.Id, name, i);
            }
        }
    }

    private static bool IsLocal(string? path)
        => !string.IsNullOrEmpty(path) && !PathRules.IsRemote(path) && !PathRules.IsInRecycleBin(path) && !PathRules.IsTempFile(path);

    private static InternalItemsQuery ItemsQuery() => new()
    {
        Recursive = true,
        IsVirtualItem = false,
        ExcludeItemTypes = [BaseItemKind.Person],
        OrderBy = [(ItemSortBy.DateCreated, SortOrder.Ascending)],
    };

    private static InternalItemsQuery PeopleQuery() => new()
    {
        IncludeItemTypes = [BaseItemKind.Person],
        OrderBy = [(ItemSortBy.DateCreated, SortOrder.Ascending)],
    };
}
