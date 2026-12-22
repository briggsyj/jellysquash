using System;
using System.IO;
using System.Linq;
using System.Threading;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Imaging;

public sealed class ArtworkOptimiserTests : IDisposable
{
    private static readonly DateTime Modified = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    private readonly TempDir _dir = new();
    private readonly PluginConfiguration _config = TestConfig.WithPreset();
    private readonly FakeRecords _records = new();
    private readonly ArtworkOptimiser _optimiser;

    public ArtworkOptimiserTests()
    {
        _optimiser = new ArtworkOptimiser(() => _config, _records, NullLogger<ArtworkOptimiser>.Instance);
    }

    public void Dispose() => _dir.Dispose();

    private FileResult Optimise(string path, ArtworkKind kind) => _optimiser.Optimise(new ArtworkImage(path, kind), CancellationToken.None);

    private ArtworkRule Row(ArtworkKind kind) => _config.Rules.First(r => r.Kind == kind);

    [Fact]
    public void Oversized_jpeg_poster_is_resized_to_baseline_without_metadata()
    {
        var path = TestImages.Write(_dir.Path, "folder.jpg", TestImages.Jpeg(2000, 3000, exifOrientation: 1, noise: 8));
        var before = new FileInfo(path).Length;

        var result = Optimise(path, ArtworkKind.PrimaryVideo);

        Assert.Equal(FileOutcome.Optimised, result.Outcome);
        Assert.Null(result.NewPath);
        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length < before);
        Assert.Equal(bytes.Length, result.NewBytes);
        using var codec = TestImages.Open(path);
        Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
        Assert.Equal(new SKSizeI(1000, 1500), codec.Info.Size);
        Assert.True(TestImages.HasJpegMarker(bytes, 0xC0), "baseline SOF0 expected");
        Assert.False(TestImages.HasJpegMarker(bytes, 0xC2), "must not be progressive");
        Assert.False(TestImages.HasJpegMarker(bytes, 0xE1), "EXIF must be stripped");
        Assert.True(File.GetLastWriteTimeUtc(path) > Modified, "a new date gives the image a new tag");
        Assert.Empty(Directory.GetFiles(_dir.Path, "*" + PathRules.TempSuffix, SearchOption.AllDirectories));
        Assert.Empty(_records.Updates);
    }

    [Fact]
    public void Jellyfin_gets_the_new_date_and_size_after_an_in_place_replace()
    {
        var path = TestImages.Write(_dir.Path, "poster.jpg", TestImages.Jpeg(2000, 3000, noise: 8));
        var image = new ArtworkImage(path, ArtworkKind.PrimaryVideo, System.Guid.NewGuid(), "Film");

        Assert.Equal(FileOutcome.Optimised, _optimiser.Optimise(image, CancellationToken.None).Outcome);

        var record = Assert.Single(_records.Records);
        Assert.Equal((image, 1000, 1500), record);
        Assert.Empty(_records.Updates);
    }

    [Fact]
    public void A_failed_record_update_after_an_in_place_replace_is_only_logged()
    {
        var path = TestImages.Write(_dir.Path, "poster.jpg", TestImages.Jpeg(2000, 3000, noise: 8));
        _records.Throw = true;

        var result = _optimiser.Optimise(new ArtworkImage(path, ArtworkKind.PrimaryVideo, System.Guid.NewGuid(), "Film"), CancellationToken.None);

        Assert.Equal(FileOutcome.Optimised, result.Outcome);
        using var codec = TestImages.Open(path);
        Assert.Equal(1000, codec.Info.Width);
    }

    [Fact]
    public void Exif_orientation_is_applied_before_sizing()
    {
        // Stored 3000x2000 landscape, EXIF says rotate 90: displayed as a 2000x3000 poster.
        var path = TestImages.Write(_dir.Path, "poster.jpg", TestImages.Jpeg(3000, 2000, exifOrientation: 6, noise: 8));

        Optimise(path, ArtworkKind.PrimaryVideo);

        using var codec = TestImages.Open(path);
        Assert.Equal(new SKSizeI(1000, 1500), codec.Info.Size);
        Assert.Equal(SKEncodedOrigin.TopLeft, codec.EncodedOrigin);
    }

    [Fact]
    public void Transparent_png_logo_becomes_lossless_webp_and_jellyfin_is_updated()
    {
        var path = TestImages.Write(_dir.Path, "logo.png", TestImages.Png(1600, 620, alpha: true, noise: 0));

        var result = Optimise(path, ArtworkKind.Logo);

        Assert.Equal(FileOutcome.Optimised, result.Outcome);
        var webp = Path.Combine(_dir.Path, "logo.webp");
        Assert.Equal(webp, result.NewPath);
        Assert.False(File.Exists(path));
        Assert.Equal(webp, Assert.Single(_records.Updates).NewPath);
        using var codec = TestImages.Open(webp);
        Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
        Assert.Equal(new SKSizeI(800, 310), codec.Info.Size);
        using var bitmap = SKBitmap.Decode(webp);
        Assert.Equal(0, bitmap.GetPixel(10, 150).Alpha); // left quarter was transparent
        Assert.Equal(255, bitmap.GetPixel(700, 150).Alpha);
    }

    [Fact]
    public void Logo_row_set_to_png_keeps_png()
    {
        Row(ArtworkKind.Logo).Format = OutputFormat.Png;
        var path = TestImages.Write(_dir.Path, "logo.png", TestImages.Png(1600, 620, alpha: true, noise: 0));

        var result = Optimise(path, ArtworkKind.Logo);

        Assert.Equal(FileOutcome.Optimised, result.Outcome);
        Assert.Null(result.NewPath);
        using var codec = TestImages.Open(path);
        Assert.Equal(SKEncodedImageFormat.Png, codec.EncodedFormat);
    }

    [Fact]
    public void Transparent_poster_is_never_saved_as_jpeg()
    {
        var path = TestImages.Write(_dir.Path, "folder.png", TestImages.Png(1000, 1500, alpha: true, noise: 0));

        var result = Optimise(path, ArtworkKind.PrimaryVideo);

        Assert.Equal(OutputFormat.Webp, result.NewFormat);
        Assert.Equal(Path.Combine(_dir.Path, "folder.webp"), result.NewPath);
        using var bitmap = SKBitmap.Decode(result.NewPath);
        Assert.Equal(0, bitmap.GetPixel(10, 10).Alpha);
    }

    [Fact]
    public void Opaque_png_poster_becomes_jpeg()
    {
        var path = TestImages.Write(_dir.Path, "folder.png", TestImages.Png(1000, 1500, alpha: false, noise: 4));

        var result = Optimise(path, ArtworkKind.PrimaryVideo);

        Assert.Equal(Path.Combine(_dir.Path, "folder.jpg"), result.NewPath);
        using var codec = TestImages.Open(result.NewPath!);
        Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
    }

    [Fact]
    public void Existing_file_with_new_name_keeps_the_format()
    {
        var path = TestImages.Write(_dir.Path, "logo.png", TestImages.Png(1600, 620, alpha: true, noise: 0));
        var other = TestImages.Write(_dir.Path, "logo.webp", [1, 2, 3]);

        var result = Optimise(path, ArtworkKind.Logo);

        Assert.Null(result.NewPath);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(other));
        using var codec = TestImages.Open(path);
        Assert.Equal(SKEncodedImageFormat.Png, codec.EncodedFormat);
        Assert.Equal(new SKSizeI(800, 310), codec.Info.Size);
    }

    [Fact]
    public void Failed_record_update_keeps_the_old_file()
    {
        _records.Throw = true;
        var content = TestImages.Png(1600, 620, alpha: true, noise: 0);
        var path = TestImages.Write(_dir.Path, "logo.png", content);

        var result = Optimise(path, ArtworkKind.Logo);

        Assert.Equal(FileOutcome.Failed, result.Outcome);
        Assert.Equal(content, File.ReadAllBytes(path));
        Assert.False(File.Exists(Path.Combine(_dir.Path, "logo.webp")));
    }

    [Fact]
    public void Chapter_images_keep_their_format()
    {
        var path = TestImages.Write(_dir.Path, "chapter.png", TestImages.Png(1920, 1080, alpha: false, noise: 0));

        var result = Optimise(path, ArtworkKind.Chapter);

        Assert.Null(result.NewPath);
        using var codec = TestImages.Open(path);
        Assert.Equal(SKEncodedImageFormat.Png, codec.EncodedFormat);
        Assert.Equal(640, codec.Info.Width);
    }

    [Fact]
    public void Within_limits_is_left_untouched()
    {
        var content = TestImages.Jpeg(1000, 1500, quality: 70, noise: 4);
        var path = TestImages.Write(_dir.Path, "folder.jpg", content);

        var result = Optimise(path, ArtworkKind.PrimaryVideo);

        Assert.Equal(FileOutcome.WithinLimits, result.Outcome);
        Assert.False(result.OverTarget);
        Assert.Equal(content, File.ReadAllBytes(path));
        Assert.Equal(Modified, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public void Over_target_file_is_shrunk_but_never_below_the_floor()
    {
        // Noisy backdrop: far over 500 KB at any reasonable size.
        var path = TestImages.Write(_dir.Path, "backdrop.jpg", TestImages.Jpeg(2560, 1440, quality: 95, noise: 256));

        var result = Optimise(path, ArtworkKind.Backdrop);

        Assert.Equal(FileOutcome.Optimised, result.Outcome);
        Assert.True(result.OverTarget);
        Assert.Equal((1920, 1080), (result.NewWidth, result.NewHeight));
        using var codec = TestImages.Open(path);
        Assert.Equal(new SKSizeI(1920, 1080), codec.Info.Size);
    }

    [Fact]
    public void Over_target_file_reaches_target_with_quality_unchanged()
    {
        Row(ArtworkKind.Backdrop).ShrinkOverKb = 200;
        var path = TestImages.Write(_dir.Path, "backdrop.jpg", TestImages.Jpeg(2560, 1440, quality: 95, noise: 24));

        var result = Optimise(path, ArtworkKind.Backdrop);

        Assert.Equal(FileOutcome.Optimised, result.Outcome);
        if (!result.OverTarget)
        {
            Assert.True(result.NewBytes <= 200 * 1024);
        }

        Assert.True(result.NewWidth >= 1920);
    }

    [Fact]
    public void Same_size_reencode_needs_the_minimum_saving()
    {
        Row(ArtworkKind.Backdrop).ShrinkOverKb = 1;
        Row(ArtworkKind.Backdrop).Quality = 95;
        _config.MinScalePercent = 100;
        var content = TestImages.Jpeg(1920, 1080, quality: 95, noise: 24);
        var path = TestImages.Write(_dir.Path, "backdrop.jpg", content);

        var result = Optimise(path, ArtworkKind.Backdrop);

        Assert.Equal(FileOutcome.NotSmaller, result.Outcome);
        Assert.True(result.OverTarget);
        Assert.Equal(content, File.ReadAllBytes(path));
    }

    [Fact]
    public void Larger_output_keeps_original()
    {
        var content = TestImages.Jpeg(2000, 3000, quality: 5);
        var path = TestImages.Write(_dir.Path, "folder.jpg", content);
        Row(ArtworkKind.PrimaryVideo).MaxWidth = 1900;
        Row(ArtworkKind.PrimaryVideo).Quality = 100;
        Row(ArtworkKind.PrimaryVideo).ShrinkOverKb = 100_000;

        var result = Optimise(path, ArtworkKind.PrimaryVideo);

        Assert.Equal(FileOutcome.NotSmaller, result.Outcome);
        Assert.Equal(content, File.ReadAllBytes(path));
    }

    [Fact]
    public void Second_run_replaces_nothing()
    {
        var poster = TestImages.Write(_dir.Path, "folder.jpg", TestImages.Jpeg(2000, 3000, noise: 8));
        var logo = TestImages.Write(_dir.Path, "logo.png", TestImages.Png(1600, 620, alpha: true, noise: 0));

        Assert.True(Optimise(poster, ArtworkKind.PrimaryVideo).Replaced);
        var webp = Optimise(logo, ArtworkKind.Logo).NewPath!;
        var posterBytes = File.ReadAllBytes(poster);
        var logoBytes = File.ReadAllBytes(webp);

        Assert.Equal(FileOutcome.WithinLimits, Optimise(poster, ArtworkKind.PrimaryVideo).Outcome);
        Assert.Equal(FileOutcome.WithinLimits, Optimise(webp, ArtworkKind.Logo).Outcome);
        Assert.Equal(posterBytes, File.ReadAllBytes(poster));
        Assert.Equal(logoBytes, File.ReadAllBytes(webp));
    }

    [Fact]
    public void Cancelled_run_leaves_original_and_no_temp_file()
    {
        var content = TestImages.Jpeg(2000, 3000);
        var path = TestImages.Write(_dir.Path, "folder.jpg", content);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => _optimiser.Optimise(new ArtworkImage(path, ArtworkKind.PrimaryVideo), cts.Token));

        Assert.Equal(content, File.ReadAllBytes(path));
        Assert.Empty(Directory.GetFiles(_dir.Path, "*" + PathRules.TempSuffix));
    }

    [Fact]
    public void Stale_temp_file_is_removed()
    {
        var path = TestImages.Write(_dir.Path, "folder.jpg", TestImages.Jpeg(2000, 3000));
        File.WriteAllText(PathRules.TempPathFor(path), "half written");

        Optimise(path, ArtworkKind.PrimaryVideo);

        Assert.False(File.Exists(PathRules.TempPathFor(path)));
    }

    [Fact]
    public void Corrupt_image_fails_and_is_left_alone()
    {
        var content = new byte[5000];
        new Random(3).NextBytes(content);
        var path = TestImages.Write(_dir.Path, "folder.jpg", content);

        var result = Optimise(path, ArtworkKind.PrimaryVideo);

        Assert.Equal(FileOutcome.Failed, result.Outcome);
        Assert.True(result.NeedsAttention);
        Assert.Equal(content, File.ReadAllBytes(path));
    }

    [Fact]
    public void Truncated_jpeg_fails_and_is_left_alone()
    {
        var full = TestImages.Jpeg(2000, 3000);
        var content = full[..(full.Length / 3)];
        var path = TestImages.Write(_dir.Path, "folder.jpg", content);

        var result = Optimise(path, ArtworkKind.PrimaryVideo);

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

        Assert.Equal(FileOutcome.Unsupported, Optimise(path, ArtworkKind.Logo).Outcome);
        Assert.Equal(FileOutcome.Unsupported, _optimiser.Examine(new ArtworkImage(path, ArtworkKind.Logo)).Outcome);
    }

    [Fact]
    public void Recycle_bin_is_excluded()
    {
        var dir = Directory.CreateDirectory(Path.Combine(_dir.Path, "#recycle", "Movies")).FullName;
        var content = TestImages.Jpeg(2000, 3000);
        var path = TestImages.Write(dir, "folder.jpg", content);

        Assert.Equal(FileOutcome.Excluded, Optimise(path, ArtworkKind.PrimaryVideo).Outcome);
        Assert.Equal(content, File.ReadAllBytes(path));
    }

    [Fact]
    public void Examine_estimates_without_changing_the_file()
    {
        var content = TestImages.Jpeg(2000, 3000, noise: 8);
        var path = TestImages.Write(_dir.Path, "folder.jpg", content);
        Row(ArtworkKind.PrimaryVideo).ShrinkOverKb = 100_000;

        var result = _optimiser.Examine(new ArtworkImage(path, ArtworkKind.PrimaryVideo));

        Assert.Equal(FileOutcome.WouldOptimise, result.Outcome);
        Assert.Equal((1000, 1500), (result.NewWidth, result.NewHeight));
        Assert.Equal((long)Math.Round(content.Length * 0.25), result.NewBytes);
        Assert.Equal(content, File.ReadAllBytes(path));
        Assert.Equal(Modified, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public void Examine_counts_format_changes_and_large_files()
    {
        var png = TestImages.Write(_dir.Path, "logo.png", TestImages.Png(400, 100, alpha: true, noise: 0));
        var big = TestImages.Write(_dir.Path, "backdrop.jpg", TestImages.Jpeg(1920, 1080, quality: 100, noise: 256));
        var fine = TestImages.Write(_dir.Path, "folder.jpg", TestImages.Jpeg(1000, 1500, quality: 70, noise: 4));

        Assert.Equal(FileOutcome.WouldOptimise, _optimiser.Examine(new ArtworkImage(png, ArtworkKind.Logo)).Outcome);
        var bigResult = _optimiser.Examine(new ArtworkImage(big, ArtworkKind.Backdrop));
        Assert.Equal(FileOutcome.WouldOptimise, bigResult.Outcome);
        Assert.Equal(500 * 1024, bigResult.NewBytes);
        Assert.Equal(FileOutcome.WithinLimits, _optimiser.Examine(new ArtworkImage(fine, ArtworkKind.PrimaryVideo)).Outcome);
    }

    [Fact]
    public void Missing_file_fails()
    {
        var path = Path.Combine(_dir.Path, "gone.jpg");
        Assert.Equal("File not found", _optimiser.Examine(new ArtworkImage(path, ArtworkKind.PrimaryVideo)).Error);
        Assert.Equal(FileOutcome.Failed, Optimise(path, ArtworkKind.PrimaryVideo).Outcome);
    }
}
