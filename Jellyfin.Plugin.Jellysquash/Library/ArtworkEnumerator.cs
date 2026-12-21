using System;
using System.Collections.Generic;
using System.Threading;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.Jellysquash.Imaging;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.Jellysquash.Library;

/// <summary>
/// Lists every local artwork file known to the library, with its image type (design D10).
/// </summary>
public class ArtworkEnumerator
{
    /// <summary>Items fetched per library query.</summary>
    public const int BatchSize = 500;

    private readonly ILibraryManager _libraryManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ArtworkEnumerator"/> class.
    /// </summary>
    /// <param name="libraryManager">Jellyfin library manager.</param>
    public ArtworkEnumerator(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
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
                    foreach (var image in ImagesOf(item))
                    {
                        if (seen.Add(image.Path))
                        {
                            yield return image;
                        }
                    }

                    onItemDone?.Invoke();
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
    /// The local, optimisable images of one item. Remote URLs, recycle-bin paths and temp files are left out.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>Its images.</returns>
    public static IEnumerable<ArtworkImage> ImagesOf(BaseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var isPerson = item is Person;
        foreach (var info in item.ImageInfos ?? [])
        {
            if (string.IsNullOrEmpty(info.Path)
                || PathRules.IsRemote(info.Path)
                || PathRules.IsInRecycleBin(info.Path)
                || PathRules.IsTempFile(info.Path))
            {
                continue;
            }

            yield return new ArtworkImage(info.Path, info.Type, isPerson);
        }
    }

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
