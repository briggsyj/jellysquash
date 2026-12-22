using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Library;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using MediaBrowser.Controller.Chapters;
using MediaBrowser.Controller.Entities.TV;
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

    private static ArtworkEnumerator Enumerator(IReadOnlyList<BaseItem> items, IReadOnlyList<BaseItem> people, TestLibrary? library = null)
    {
        library ??= new TestLibrary();
        library.Items.AddRange(items);
        library.People.AddRange(people);
        return new ArtworkEnumerator(library.Manager, library.ChapterManager);
    }

    [Fact]
    public void Lists_local_images_with_their_row_and_item()
    {
        var movie = new Movie
        {
            Name = "A",
            ImageInfos =
            [
                Img("/FilmAndTV/Movies/A/folder.jpg", ImageType.Primary),
                Img("/FilmAndTV/Movies/A/backdrop.jpg", ImageType.Backdrop),
                Img("https://image.tmdb.org/t/p/original/x.jpg", ImageType.Logo),
                Img("/FilmAndTV/#recycle/Movies/A/old.jpg", ImageType.Thumb),
                Img("/FilmAndTV/Movies/A/.folder.jpg.jellysquash.tmp", ImageType.Primary),
                Img("/FilmAndTV/Movies/A/profile.jpg", ImageType.Profile),
            ],
        };
        var person = new Person { Name = "Jane", ImageInfos = [Img("/config/metadata/People/J/Jane/folder.jpg", ImageType.Primary)] };

        var images = Enumerator([movie], [person]).Enumerate(null, CancellationToken.None).ToList();

        Assert.Equal(
            [
                new ArtworkImage("/FilmAndTV/Movies/A/folder.jpg", ArtworkKind.PrimaryVideo, movie.Id, "A"),
                new ArtworkImage("/FilmAndTV/Movies/A/backdrop.jpg", ArtworkKind.Backdrop, movie.Id, "A"),
                new ArtworkImage("/config/metadata/People/J/Jane/folder.jpg", ArtworkKind.PrimaryPerson, person.Id, "Jane"),
            ],
            images);
    }

    [Fact]
    public void Shared_artwork_is_listed_once()
    {
        var a = new Movie { ImageInfos = [Img("/m/shared.jpg", ImageType.Primary)] };
        var b = new Movie { ImageInfos = [Img("/m/shared.jpg", ImageType.Primary)] };

        Assert.Single(Enumerator([a, b], []).Enumerate(null, CancellationToken.None));
    }

    [Fact]
    public void Pages_through_large_libraries_and_reports_progress()
    {
        var items = Enumerable.Range(0, (ArtworkEnumerator.BatchSize * 2) + 7)
            .Select(i => (BaseItem)new Movie { ImageInfos = [Img($"/m/{i}/folder.jpg", ImageType.Primary)] })
            .ToList();
        var enumerator = Enumerator(items, []);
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

        Assert.ThrowsAny<OperationCanceledException>(() => Enumerator(items, []).Enumerate(null, cts.Token).ToList());
    }

    [Fact]
    public void Episode_stills_and_chapter_images_get_their_rows()
    {
        var library = new TestLibrary();
        var episode = new Episode { Id = Guid.NewGuid(), Name = "Pilot", ImageInfos = [Img("/tv/S01E01.jpg", ImageType.Primary)] };
        library.Chapters[episode.Id] =
        [
            new ChapterInfo { ImagePath = "/config/metadata/chapters/1.jpg" },
            new ChapterInfo { ImagePath = null },
            new ChapterInfo { ImagePath = "/config/metadata/chapters/3.jpg" },
        ];

        var images = Enumerator([episode], [], library).Enumerate(null, CancellationToken.None).ToList();

        Assert.Equal(
            [
                new ArtworkImage("/tv/S01E01.jpg", ArtworkKind.PrimaryEpisode, episode.Id, "Pilot"),
                new ArtworkImage("/config/metadata/chapters/1.jpg", ArtworkKind.Chapter, episode.Id, "Pilot", 0),
                new ArtworkImage("/config/metadata/chapters/3.jpg", ArtworkKind.Chapter, episode.Id, "Pilot", 2),
            ],
            images);
    }
}
