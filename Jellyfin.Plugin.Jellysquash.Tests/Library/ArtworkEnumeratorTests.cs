using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Library;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using NSubstitute;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Library;

public class ArtworkEnumeratorTests
{
    private static ItemImageInfo Img(string path, ImageType type) => new() { Path = path, Type = type };

    private static ILibraryManager Library(IReadOnlyList<BaseItem> items, IReadOnlyList<BaseItem> people)
    {
        var library = Substitute.For<ILibraryManager>();
        library.GetItemList(Arg.Any<InternalItemsQuery>()).Returns(call =>
        {
            var q = call.Arg<InternalItemsQuery>();
            var source = q.IncludeItemTypes.Contains(BaseItemKind.Person) ? people : items;
            return source.Skip(q.StartIndex ?? 0).Take(q.Limit ?? int.MaxValue).ToList();
        });
        library.GetCount(Arg.Any<InternalItemsQuery>()).Returns(call =>
            call.Arg<InternalItemsQuery>().IncludeItemTypes.Contains(BaseItemKind.Person) ? people.Count : items.Count);
        return library;
    }

    [Fact]
    public void Lists_local_images_with_type_and_person_flag()
    {
        var movie = new Movie
        {
            ImageInfos =
            [
                Img("/FilmAndTV/Movies/A/folder.jpg", ImageType.Primary),
                Img("/FilmAndTV/Movies/A/backdrop.jpg", ImageType.Backdrop),
                Img("https://image.tmdb.org/t/p/original/x.jpg", ImageType.Logo),
                Img("/FilmAndTV/#recycle/Movies/A/old.jpg", ImageType.Thumb),
                Img("/FilmAndTV/Movies/A/.folder.jpg.jellysquash.tmp", ImageType.Primary),
            ],
        };
        var person = new Person { ImageInfos = [Img("/config/metadata/People/J/Jane/folder.jpg", ImageType.Primary)] };

        var images = new ArtworkEnumerator(Library([movie], [person])).Enumerate(null, CancellationToken.None).ToList();

        Assert.Equal(
            [
                new ArtworkImage("/FilmAndTV/Movies/A/folder.jpg", ImageType.Primary, false),
                new ArtworkImage("/FilmAndTV/Movies/A/backdrop.jpg", ImageType.Backdrop, false),
                new ArtworkImage("/config/metadata/People/J/Jane/folder.jpg", ImageType.Primary, true),
            ],
            images);
    }

    [Fact]
    public void Shared_artwork_is_listed_once()
    {
        var a = new Movie { ImageInfos = [Img("/m/shared.jpg", ImageType.Primary)] };
        var b = new Movie { ImageInfos = [Img("/m/shared.jpg", ImageType.Primary)] };

        Assert.Single(new ArtworkEnumerator(Library([a, b], [])).Enumerate(null, CancellationToken.None));
    }

    [Fact]
    public void Pages_through_large_libraries_and_reports_progress()
    {
        var items = Enumerable.Range(0, (ArtworkEnumerator.BatchSize * 2) + 7)
            .Select(i => (BaseItem)new Movie { ImageInfos = [Img($"/m/{i}/folder.jpg", ImageType.Primary)] })
            .ToList();
        var enumerator = new ArtworkEnumerator(Library(items, []));
        var done = 0;

        var count = enumerator.Enumerate(() => done++, CancellationToken.None).Count();

        Assert.Equal(items.Count, count);
        Assert.Equal(items.Count, done);
        Assert.Equal(items.Count, enumerator.CountItems());
    }

    [Fact]
    public void Honours_cancellation()
    {
        var items = Enumerable.Range(0, 10).Select(i => (BaseItem)new Movie { ImageInfos = [] }).ToList();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => new ArtworkEnumerator(Library(items, [])).Enumerate(null, cts.Token).ToList());
    }
}
