using System;
using System.IO;
using SkiaSharp;

namespace Jellyfin.Plugin.Jellysquash.Tests.TestSupport;

/// <summary>Builds test images on disk.</summary>
internal static class TestImages
{
    public static byte[] Jpeg(int width, int height, int quality = 95, byte? exifOrientation = null, int seed = 1, int noise = 48)
    {
        using var bitmap = Noise(width, height, opaque: true, seed, noise);
        using var data = bitmap.PeekPixels().Encode(new SKJpegEncoderOptions(quality, SKJpegEncoderDownsample.Downsample420, SKJpegEncoderAlphaOption.Ignore));
        var bytes = data!.ToArray();
        return exifOrientation is { } o ? InsertExifOrientation(bytes, o) : bytes;
    }

    public static byte[] Png(int width, int height, bool alpha, int seed = 1, int noise = 48)
    {
        using var bitmap = Noise(width, height, opaque: !alpha, seed, noise);
        using var data = bitmap.PeekPixels().Encode(new SKPngEncoderOptions(SKPngEncoderFilterFlags.AllFilters, 6));
        return data!.ToArray();
    }

    // Smallest valid 1x1 GIF.
    public static byte[] Gif() => Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");

    public static string Write(string dir, string name, byte[] content, DateTime? modifiedUtc = null)
    {
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, content);
        File.SetLastWriteTimeUtc(path, modifiedUtc ?? new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        return path;
    }

    public static SKCodec Open(string path) => SKCodec.Create(path) ?? throw new InvalidOperationException("not an image: " + path);

    /// <summary>Whether the JPEG has a marker (e.g. 0xC0 baseline SOF0, 0xC2 progressive, 0xE1 APP1/EXIF).</summary>
    public static bool HasJpegMarker(byte[] jpeg, byte marker)
    {
        var i = 2; // after SOI
        while (i + 4 <= jpeg.Length && jpeg[i] == 0xFF)
        {
            var m = jpeg[i + 1];
            if (m == marker)
            {
                return true;
            }

            if (m == 0xDA)
            {
                return false; // start of scan: no more headers
            }

            var len = (jpeg[i + 2] << 8) | jpeg[i + 3];
            i += 2 + len;
        }

        return false;
    }

    private static SKBitmap Noise(int width, int height, bool opaque, int seed, int noise)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, opaque ? SKAlphaType.Opaque : SKAlphaType.Unpremul));
        var rng = new Random(seed);
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = ((y * width) + x) * 4;

                // Smooth gradient plus noise: realistic enough to compress, never trivially small.
                pixels[i] = (byte)((x * 255 / width) ^ rng.Next(noise));
                pixels[i + 1] = (byte)((y * 255 / height) ^ rng.Next(noise));
                pixels[i + 2] = (byte)(((x + y) * 255 / (width + height)) ^ rng.Next(noise));
                pixels[i + 3] = opaque ? (byte)255 : (byte)(x < width / 4 ? 0 : 255);
            }
        }

        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);
        return bitmap;
    }

    private static byte[] InsertExifOrientation(byte[] jpeg, byte orientation)
    {
        byte[] tiff =
        [
            (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, // big-endian TIFF header, IFD at 8
            0, 1, // one entry
            0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, orientation, 0, 0, // Orientation, SHORT, 1
            0, 0, 0, 0, // no next IFD
        ];
        var payloadLength = 6 + tiff.Length + 2;
        using var ms = new MemoryStream();
        ms.Write(jpeg, 0, 2); // SOI
        ms.Write([0xFF, 0xE1, (byte)(payloadLength >> 8), (byte)payloadLength]);
        ms.Write("Exif\0\0"u8);
        ms.Write(tiff);
        ms.Write(jpeg, 2, jpeg.Length - 2);
        return ms.ToArray();
    }
}

/// <summary>A temp folder deleted after the test.</summary>
internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jellysquash-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
