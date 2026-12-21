using System;
using System.IO;
using System.Threading;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Imaging;

public sealed class ArtworkOptimiserTests : IDisposable
{
    private static readonly DateTime Modified = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    private readonly TempDir _dir = new();
    private readonly ArtworkOptimiser _optimiser = new(() => new PluginConfiguration(), NullLogger<ArtworkOptimiser>.Instance);

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Oversized_jpeg_poster_is_resized_to_baseline_without_metadata()
    {
        var path = TestImages.Write(_dir.Path, "folder.jpg", TestImages.Jpeg(2000, 3000, exifOrientation: 1));
        var before = new FileInfo(path).Length;

        var result = _optimiser.Optimise(new ArtworkImage(path, ImageType.Primary, false), CancellationToken.None);

        Assert.Equal(FileOutcome.Resized, result.Outcome);
        Assert.Equal(ImageCategory.Poster, result.Category);
        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length < before);
        Assert.Equal(bytes.Length, result.NewBytes);
        using var codec = TestImages.Open(path);
        Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
        Assert.Equal(new SKSizeI(1000, 1500), codec.Info.Size);
        Assert.True(TestImages.HasJpegMarker(bytes, 0xC0), "baseline SOF0 expected");
        Assert.False(TestImages.HasJpegMarker(bytes, 0xC2), "must not be progressive");
        Assert.False(TestImages.HasJpegMarker(bytes, 0xE1), "EXIF must be stripped");
        Assert.Equal(Modified, File.GetLastWriteTimeUtc(path));
        Assert.Empty(Directory.GetFiles(_dir.Path, "*" + PathRules.TempSuffix, SearchOption.AllDirectories));
    }

    [Fact]
    public void Exif_orientation_is_applied_before_sizing()
    {
        // Stored 3000x2000 landscape, EXIF says rotate 90: displayed as a 2000x3000 poster.
        var path = TestImages.Write(_dir.Path, "poster.jpg", TestImages.Jpeg(3000, 2000, exifOrientation: 6));

        var result = _optimiser.Optimise(new ArtworkImage(path, ImageType.Primary, false), CancellationToken.None);

        Assert.Equal(ImageCategory.Poster, result.Category);
        using var codec = TestImages.Open(path);
        Assert.Equal(new SKSizeI(1000, 1500), codec.Info.Size);
        Assert.Equal(SKEncodedOrigin.TopLeft, codec.EncodedOrigin);
    }

    [Fact]
    public void Png_logo_with_alpha_stays_png_and_keeps_transparency()
    {
        var path = TestImages.Write(_dir.Path, "logo.png", TestImages.Png(1600, 620, alpha: true));

        var result = _optimiser.Optimise(new ArtworkImage(path, ImageType.Logo, false), CancellationToken.None);

        Assert.Equal(FileOutcome.Resized, result.Outcome);
        using var codec = TestImages.Open(path);
        Assert.Equal(SKEncodedImageFormat.Png, codec.EncodedFormat);
        Assert.Equal(new SKSizeI(800, 310), codec.Info.Size);
        using var bitmap = SKBitmap.Decode(path);
        Assert.Equal(0, bitmap.GetPixel(10, 150).Alpha); // left quarter was transparent
        Assert.Equal(255, bitmap.GetPixel(700, 150).Alpha);
    }

    [Fact]
    public void Within_limits_is_left_untouched()
    {
        var content = TestImages.Jpeg(1000, 1500);
        var path = TestImages.Write(_dir.Path, "folder.jpg", content);

        var result = _optimiser.Optimise(new ArtworkImage(path, ImageType.Primary, false), CancellationToken.None);

        Assert.Equal(FileOutcome.WithinLimits, result.Outcome);
        Assert.Equal(content, File.ReadAllBytes(path));
        Assert.Equal(Modified, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public void Larger_output_keeps_original()
    {
        // Heavily compressed original: a q85 re-encode at half size comes out larger.
        var content = TestImages.Jpeg(2000, 3000, quality: 5);
        var path = TestImages.Write(_dir.Path, "folder.jpg", content);
        var config = new PluginConfiguration { PosterMaxWidth = 1900, PosterMaxHeight = 2850, PosterQuality = 100 };
        var optimiser = new ArtworkOptimiser(() => config, NullLogger<ArtworkOptimiser>.Instance);

        var result = optimiser.Optimise(new ArtworkImage(path, ImageType.Primary, false), CancellationToken.None);

        Assert.Equal(FileOutcome.NotSmaller, result.Outcome);
        Assert.Equal(content, File.ReadAllBytes(path));
    }

    [Fact]
    public void Backdrop_within_limits_is_recompressed_only_with_large_saving()
    {
        var big = TestImages.Write(_dir.Path, "backdrop.jpg", TestImages.Jpeg(1920, 1080, quality: 100));
        var small = TestImages.Write(_dir.Path, "backdrop1.jpg", TestImages.Jpeg(1920, 1080, quality: 80, seed: 2));
        var smallBytes = File.ReadAllBytes(small);

        var bigResult = _optimiser.Optimise(new ArtworkImage(big, ImageType.Backdrop, false), CancellationToken.None);
        var smallResult = _optimiser.Optimise(new ArtworkImage(small, ImageType.Backdrop, false), CancellationToken.None);

        Assert.Equal(FileOutcome.Recompressed, bigResult.Outcome);
        Assert.True(bigResult.NewBytes < bigResult.OriginalBytes * 0.8);
        Assert.Equal(Modified, File.GetLastWriteTimeUtc(big));
        Assert.Equal(FileOutcome.NotSmaller, smallResult.Outcome);
        Assert.Equal(smallBytes, File.ReadAllBytes(small));
    }

    [Fact]
    public void Second_run_replaces_nothing()
    {
        var poster = TestImages.Write(_dir.Path, "folder.jpg", TestImages.Jpeg(2000, 3000));
        var backdrop = TestImages.Write(_dir.Path, "backdrop.jpg", TestImages.Jpeg(1920, 1080, quality: 100));

        Assert.True(_optimiser.Optimise(new ArtworkImage(poster, ImageType.Primary, false), CancellationToken.None).Replaced);
        Assert.True(_optimiser.Optimise(new ArtworkImage(backdrop, ImageType.Backdrop, false), CancellationToken.None).Replaced);
        var posterBytes = File.ReadAllBytes(poster);
        var backdropBytes = File.ReadAllBytes(backdrop);

        Assert.False(_optimiser.Optimise(new ArtworkImage(poster, ImageType.Primary, false), CancellationToken.None).Replaced);
        Assert.False(_optimiser.Optimise(new ArtworkImage(backdrop, ImageType.Backdrop, false), CancellationToken.None).Replaced);
        Assert.Equal(posterBytes, File.ReadAllBytes(poster));
        Assert.Equal(backdropBytes, File.ReadAllBytes(backdrop));
    }

    [Fact]
    public void Cancelled_run_leaves_original_and_no_temp_file()
    {
        var content = TestImages.Jpeg(2000, 3000);
        var path = TestImages.Write(_dir.Path, "folder.jpg", content);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => _optimiser.Optimise(new ArtworkImage(path, ImageType.Primary, false), cts.Token));

        Assert.Equal(content, File.ReadAllBytes(path));
        Assert.Empty(Directory.GetFiles(_dir.Path, "*" + PathRules.TempSuffix));
    }

    [Fact]
    public void Stale_temp_file_is_removed()
    {
        var path = TestImages.Write(_dir.Path, "folder.jpg", TestImages.Jpeg(2000, 3000));
        File.WriteAllText(PathRules.TempPathFor(path), "half written");

        _optimiser.Optimise(new ArtworkImage(path, ImageType.Primary, false), CancellationToken.None);

        Assert.False(File.Exists(PathRules.TempPathFor(path)));
    }

    [Fact]
    public void Corrupt_image_fails_and_is_left_alone()
    {
        var content = new byte[5000];
        new Random(3).NextBytes(content);
        var path = TestImages.Write(_dir.Path, "folder.jpg", content);

        var result = _optimiser.Optimise(new ArtworkImage(path, ImageType.Primary, false), CancellationToken.None);

        Assert.Equal(FileOutcome.Failed, result.Outcome);
        Assert.Equal(content, File.ReadAllBytes(path));
    }

    [Fact]
    public void Truncated_jpeg_fails_and_is_left_alone()
    {
        var full = TestImages.Jpeg(2000, 3000);
        var content = full[..(full.Length / 3)];
        var path = TestImages.Write(_dir.Path, "folder.jpg", content);

        var result = _optimiser.Optimise(new ArtworkImage(path, ImageType.Primary, false), CancellationToken.None);

        // A partly decoded image must never replace the original.
        Assert.Equal(FileOutcome.Failed, result.Outcome);
        Assert.Equal(content, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData("anim.gif")]
    [InlineData("logo.svg")]
    public void Unsupported_formats_are_skipped(string name)
    {
        var content = name.EndsWith(".gif", StringComparison.Ordinal) ? TestImages.Gif() : "<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray();
        var path = TestImages.Write(_dir.Path, name, content);

        Assert.Equal(FileOutcome.Unsupported, _optimiser.Optimise(new ArtworkImage(path, ImageType.Logo, false), CancellationToken.None).Outcome);
        Assert.Equal(FileOutcome.Unsupported, _optimiser.Examine(new ArtworkImage(path, ImageType.Logo, false)).Outcome);
    }

    [Fact]
    public void Recycle_bin_is_excluded()
    {
        var dir = Directory.CreateDirectory(Path.Combine(_dir.Path, "#recycle", "Movies")).FullName;
        var content = TestImages.Jpeg(2000, 3000);
        var path = TestImages.Write(dir, "folder.jpg", content);

        Assert.Equal(FileOutcome.Excluded, _optimiser.Optimise(new ArtworkImage(path, ImageType.Primary, false), CancellationToken.None).Outcome);
        Assert.Equal(content, File.ReadAllBytes(path));
    }

    [Fact]
    public void Chapter_images_are_excluded()
    {
        var path = TestImages.Write(_dir.Path, "chapter.jpg", TestImages.Jpeg(3840, 2160));
        Assert.Equal(FileOutcome.Excluded, _optimiser.Optimise(new ArtworkImage(path, ImageType.Chapter, false), CancellationToken.None).Outcome);
    }

    [Fact]
    public void Examine_estimates_without_changing_the_file()
    {
        var content = TestImages.Jpeg(2000, 3000);
        var path = TestImages.Write(_dir.Path, "folder.jpg", content);

        var result = _optimiser.Examine(new ArtworkImage(path, ImageType.Primary, false));

        Assert.Equal(FileOutcome.WouldResize, result.Outcome);
        Assert.Equal((1000, 1500), (result.NewWidth, result.NewHeight));
        Assert.Equal((long)Math.Round(content.Length * 0.25), result.NewBytes);
        Assert.Equal(content, File.ReadAllBytes(path));
        Assert.Equal(Modified, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public void Examine_reads_real_dimensions_after_optimising()
    {
        var path = TestImages.Write(_dir.Path, "folder.jpg", TestImages.Jpeg(2000, 3000));
        _optimiser.Optimise(new ArtworkImage(path, ImageType.Primary, false), CancellationToken.None);

        Assert.Equal(FileOutcome.WithinLimits, _optimiser.Examine(new ArtworkImage(path, ImageType.Primary, false)).Outcome);
    }

    [Fact]
    public void Missing_file_fails()
    {
        var path = Path.Combine(_dir.Path, "gone.jpg");
        Assert.Equal(FileOutcome.Failed, _optimiser.Examine(new ArtworkImage(path, ImageType.Primary, false)).Outcome);
        Assert.Equal(FileOutcome.Failed, _optimiser.Optimise(new ArtworkImage(path, ImageType.Primary, false), CancellationToken.None).Outcome);
    }
}
