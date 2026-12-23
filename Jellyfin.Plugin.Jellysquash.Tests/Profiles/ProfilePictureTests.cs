using System;
using System.IO;
using Jellyfin.Plugin.Jellysquash.Profiles;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Profiles;

public sealed class ProfilePictureTests : IDisposable
{
    private static readonly byte[] _jpeg = [0xFF, 0xD8, 0xFF, 0xE0];
    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] _webp = [.. "RIFF"u8, 0, 0, 0, 0, .. "WEBP"u8];

    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private ProfilePictureWarning? Check(byte[] start, long length)
    {
        var path = Path.Combine(_dir.Path, "profile.jpg");
        using (var stream = File.Create(path))
        {
            stream.Write(start);
            stream.SetLength(length);
        }

        return ProfilePictureCheck.Check(Guid.Empty, "Sam", path);
    }

    [Fact]
    public void Small_web_formats_raise_nothing()
    {
        foreach (var start in new[] { _jpeg, _png, _webp })
        {
            Assert.Null(Check(start, ProfilePictureCheck.MaxBytes));
        }
    }

    [Fact]
    public void Over_the_limit_warns_whatever_the_format()
    {
        var warning = Check(_png, ProfilePictureCheck.MaxBytes + 1)!;
        Assert.Equal(("Sam", "PNG", true, false), (warning.UserName, warning.Format, warning.TooLarge, warning.WrongFormat));
    }

    [Theory]
    [InlineData("GIF89a", "GIF")]
    [InlineData("BM6000", "BMP")]
    [InlineData("II*\0", "TIFF")]
    [InlineData("MM\0*", "TIFF")]
    [InlineData("<svg>", "Unknown")]
    public void Other_formats_warn_at_any_size(string start, string format)
    {
        // The file is named .jpg: the contents decide.
        var warning = Check(System.Text.Encoding.ASCII.GetBytes(start), 2000)!;
        Assert.Equal((format, false, true), (warning.Format, warning.TooLarge, warning.WrongFormat));
    }

    [Fact]
    public void No_picture_or_missing_file_raises_nothing()
    {
        Assert.Null(ProfilePictureCheck.Check(Guid.Empty, "Sam", null));
        Assert.Null(ProfilePictureCheck.Check(Guid.Empty, "Sam", Path.Combine(_dir.Path, "gone.png")));
    }
}
