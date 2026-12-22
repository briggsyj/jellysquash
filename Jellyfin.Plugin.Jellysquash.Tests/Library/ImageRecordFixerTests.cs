using System;
using System.IO;
using Jellyfin.Plugin.Jellysquash.Library;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Model.Entities;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Library;

public sealed class ImageRecordFixerTests : IDisposable
{
    private static readonly DateTime Old = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    private static readonly DateTime Now = new(2026, 12, 22, 15, 0, 0, DateTimeKind.Utc);
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private ItemImageInfo Image(string name, int fileWidth, int fileHeight, int storedWidth, int storedHeight)
    {
        var path = TestImages.Write(_dir.Path, name, TestImages.Jpeg(fileWidth, fileHeight, noise: 4), Old);
        return new ItemImageInfo { Path = path, Type = ImageType.Primary, Width = storedWidth, Height = storedHeight, DateModified = Old };
    }

    [Fact]
    public void An_optimised_image_gets_its_real_size_and_a_new_date()
    {
        var info = Image("folder.jpg", 1000, 1500, 2000, 3000);
        var item = new Movie { ImageInfos = [info] };

        Assert.Equal(1, ImageRecordFixer.Fix(item, Now));

        Assert.Equal((1000, 1500), (info.Width, info.Height));
        Assert.Equal(Now, File.GetLastWriteTimeUtc(info.Path));
        Assert.Equal(Now, info.DateModified);
    }

    [Fact]
    public void Matching_unknown_and_larger_records_are_left_alone()
    {
        var same = Image("same.jpg", 1000, 1500, 1000, 1500);
        var unknown = Image("unknown.jpg", 1000, 1500, 0, 0);
        var larger = Image("larger.jpg", 1000, 1500, 500, 750);
        var item = new Movie { ImageInfos = [same, unknown, larger] };

        Assert.Equal(0, ImageRecordFixer.Fix(item, Now));

        foreach (var info in item.ImageInfos)
        {
            Assert.Equal(Old, File.GetLastWriteTimeUtc(info.Path));
            Assert.Equal(Old, info.DateModified);
        }
    }

    [Fact]
    public void Missing_files_are_skipped()
    {
        var item = new Movie { ImageInfos = [new ItemImageInfo { Path = Path.Combine(_dir.Path, "gone.jpg"), Width = 2000, Height = 3000 }] };

        Assert.Equal(0, ImageRecordFixer.Fix(item, Now));
    }
}
