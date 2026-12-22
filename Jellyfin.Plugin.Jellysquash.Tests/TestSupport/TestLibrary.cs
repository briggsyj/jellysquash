using System.Collections.Generic;
using System.Linq;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Jellysquash.Imaging;
using MediaBrowser.Controller.Chapters;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using NSubstitute;

namespace Jellyfin.Plugin.Jellysquash.Tests.TestSupport;

/// <summary>Fake library and chapter manager over in-memory items.</summary>
internal sealed class TestLibrary
{
    public List<BaseItem> Items { get; } = [];

    public List<BaseItem> People { get; } = [];

    public Dictionary<System.Guid, List<ChapterInfo>> Chapters { get; } = [];

    public ILibraryManager Manager { get; }

    public IChapterManager ChapterManager { get; }

    public TestLibrary()
    {
        Manager = Substitute.For<ILibraryManager>();
        Manager.GetItemList(Arg.Any<InternalItemsQuery>()).Returns(call =>
        {
            var q = call.Arg<InternalItemsQuery>();
            var source = q.IncludeItemTypes.Contains(BaseItemKind.Person) ? People : Items;
            return source.Skip(q.StartIndex ?? 0).Take(q.Limit ?? int.MaxValue).ToList();
        });
        Manager.GetCount(Arg.Any<InternalItemsQuery>()).Returns(call =>
            call.Arg<InternalItemsQuery>().IncludeItemTypes.Contains(BaseItemKind.Person) ? People.Count : Items.Count);
        Manager.GetItemById(Arg.Any<System.Guid>()).Returns(call => Items.Concat(People).FirstOrDefault(i => i.Id == call.Arg<System.Guid>()));

        ChapterManager = Substitute.For<IChapterManager>();
        ChapterManager.GetChapters(Arg.Any<System.Guid>()).Returns(call =>
            Chapters.TryGetValue(call.Arg<System.Guid>(), out var list) ? list.Select(c => new ChapterInfo { ImagePath = c.ImagePath, Name = c.Name }).ToList() : new List<ChapterInfo>());
    }
}

/// <summary>Records path updates instead of touching Jellyfin.</summary>
internal sealed class FakeRecords : IArtworkRecordUpdater
{
    public List<(ArtworkImage Image, string NewPath)> Updates { get; } = [];

    public List<(ArtworkImage Image, int Width, int Height)> Records { get; } = [];

    public bool Throw { get; set; }

    public void Update(ArtworkImage image, string? newPath, int width, int height)
    {
        if (Throw)
        {
            throw new System.InvalidOperationException("database locked");
        }

        Records.Add((image, width, height));
        if (newPath is not null)
        {
            Updates.Add((image, newPath));
        }
    }
}

/// <summary>Synchronous progress.</summary>
internal sealed class SyncProgress(System.Action<double> report) : System.IProgress<double>
{
    public void Report(double value) => report(value);
}
