using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Rules;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace Jellyfin.Plugin.Jellysquash.Imaging;

/// <summary>
/// Examines and optimises one image at a time (design D4, D7, D8).
/// Shared by the scan task, the optimise task and the automatic hook.
/// </summary>
public class ArtworkOptimiser
{
    private static readonly ConcurrentDictionary<string, byte> _inProgress = new(StringComparer.Ordinal);

    private readonly Func<PluginConfiguration> _config;
    private readonly ILogger<ArtworkOptimiser> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ArtworkOptimiser"/> class.
    /// </summary>
    /// <param name="config">Returns the current settings (read for every image).</param>
    /// <param name="logger">Logger.</param>
    public ArtworkOptimiser(Func<PluginConfiguration> config, ILogger<ArtworkOptimiser> logger)
    {
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Scan only: works out what would happen to an image without changing it.
    /// Reads only the image header.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <returns>The result, with <see cref="FileResult.NewBytes"/> as an estimate.</returns>
    public FileResult Examine(ArtworkImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (PathRules.IsInRecycleBin(image.Path) || PathRules.IsTempFile(image.Path))
        {
            return Log(new FileResult(image.Path, ImageCategory.Excluded, FileOutcome.Excluded));
        }

        try
        {
            var length = new FileInfo(image.Path).Length;
            using var codec = SKCodec.Create(image.Path, out var codecResult);
            if (codec is null)
            {
                return Log(IsVectorFile(image.Path)
                    ? new FileResult(image.Path, ImageCategory.Excluded, FileOutcome.Unsupported, OriginalBytes: length)
                    : new FileResult(image.Path, ImageCategory.Excluded, FileOutcome.Failed, OriginalBytes: length, Error: $"Cannot read image header ({codecResult})"));
            }

            var (width, height) = OrientedSize(codec);
            var category = CategoryClassifier.Classify(image.Type, image.IsPerson, width, height);
            var rule = _config().GetRule(category);
            if (rule is null)
            {
                return Log(new FileResult(image.Path, category, FileOutcome.Excluded, width, height, length));
            }

            if (!IsSupported(codec.EncodedFormat))
            {
                return Log(new FileResult(image.Path, category, FileOutcome.Unsupported, width, height, length));
            }

            var plan = SizePlanner.Plan(rule, width, height);
            if (plan.Action != SizeAction.Resize)
            {
                // In-limit backdrops are not counted: their saving is only known after re-encoding.
                return Log(new FileResult(image.Path, category, FileOutcome.WithinLimits, width, height, length, width, height, length));
            }

            var ratio = (double)plan.Width * plan.Height / ((double)width * height);
            var estimate = Math.Min(length, (long)Math.Round(length * ratio));
            return Log(new FileResult(image.Path, category, FileOutcome.WouldResize, width, height, length, plan.Width, plan.Height, estimate));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Log(new FileResult(image.Path, ImageCategory.Excluded, FileOutcome.Failed, Error: ex.Message));
        }
    }

    /// <summary>
    /// Optimises an image if it needs it, replacing the file safely.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="cancellationToken">Cancellation token, honoured before the file is replaced.</param>
    /// <returns>The result.</returns>
    public FileResult Optimise(ArtworkImage image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (PathRules.IsInRecycleBin(image.Path) || PathRules.IsTempFile(image.Path))
        {
            return Log(new FileResult(image.Path, ImageCategory.Excluded, FileOutcome.Excluded));
        }

        if (!_inProgress.TryAdd(image.Path, 0))
        {
            return Log(new FileResult(image.Path, ImageCategory.Excluded, FileOutcome.Busy));
        }

        try
        {
            return Log(OptimiseCore(image, cancellationToken));
        }
        finally
        {
            _inProgress.TryRemove(image.Path, out _);
        }
    }

    internal static bool IsSupported(SKEncodedImageFormat format)
        => format is SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp;

    private static bool IsVectorFile(string path) => path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase);

    private static (int Width, int Height) OrientedSize(SKCodec codec)
    {
        var info = codec.Info;
        return SwapsAxes(codec.EncodedOrigin) ? (info.Height, info.Width) : (info.Width, info.Height);
    }

    private static bool SwapsAxes(SKEncodedOrigin origin)
        => origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

    private FileResult OptimiseCore(ArtworkImage image, CancellationToken cancellationToken)
    {
        var path = image.Path;
        var tempPath = PathRules.TempPathFor(path);
        DeleteQuietly(tempPath); // stale temp from an interrupted run

        byte[] original;
        DateTime modifiedUtc;
        try
        {
            modifiedUtc = File.GetLastWriteTimeUtc(path);

            // One large read: cheap over SMB, unlike Skia's 1 KB reads.
            original = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileResult(path, ImageCategory.Excluded, FileOutcome.Failed, Error: ex.Message);
        }

        using var data = SKData.CreateCopy(original);
        using var codec = SKCodec.Create(data);
        if (codec is null)
        {
            return IsVectorFile(path)
                ? new FileResult(path, ImageCategory.Excluded, FileOutcome.Unsupported, OriginalBytes: original.LongLength)
                : new FileResult(path, ImageCategory.Excluded, FileOutcome.Failed, OriginalBytes: original.LongLength, Error: "Cannot decode image");
        }

        var (width, height) = OrientedSize(codec);
        var category = CategoryClassifier.Classify(image.Type, image.IsPerson, width, height);
        var rule = _config().GetRule(category);
        var baseResult = new FileResult(path, category, FileOutcome.WithinLimits, width, height, original.LongLength, width, height, original.LongLength);
        if (rule is null)
        {
            return baseResult with { Outcome = FileOutcome.Excluded };
        }

        var format = codec.EncodedFormat;
        if (!IsSupported(format))
        {
            return baseResult with { Outcome = FileOutcome.Unsupported };
        }

        var plan = SizePlanner.Plan(rule, width, height);
        if (plan.Action == SizeAction.Skip)
        {
            return baseResult;
        }

        cancellationToken.ThrowIfCancellationRequested();

        byte[] encoded;
        try
        {
            encoded = Encode(codec, format, plan, rule.Quality);
        }
        catch (InvalidOperationException ex)
        {
            return baseResult with { Outcome = FileOutcome.Failed, Error = ex.Message };
        }

        var result = baseResult with { NewWidth = plan.Width, NewHeight = plan.Height, NewBytes = encoded.LongLength };
        if (!SizePlanner.ShouldReplace(plan, rule, original.LongLength, encoded.LongLength))
        {
            return result with { Outcome = FileOutcome.NotSmaller };
        }

        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            ReplaceAtomically(path, tempPath, encoded, modifiedUtc, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return result with { Outcome = FileOutcome.Failed, Error = ex.Message };
        }

        return result with { Outcome = plan.Action == SizeAction.Resize ? FileOutcome.Resized : FileOutcome.Recompressed };
    }

    internal static byte[] Encode(SKCodec codec, SKEncodedImageFormat format, SizePlan plan, int quality)
    {
        var info = codec.Info;
        var decodeInfo = new SKImageInfo(info.Width, info.Height, SKImageInfo.PlatformColorType, info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
        using var decoded = new SKBitmap(decodeInfo);
        var decodeResult = codec.GetPixels(decodeInfo, decoded.GetPixels());
        if (decodeResult != SKCodecResult.Success)
        {
            throw new InvalidOperationException($"Cannot decode image ({decodeResult})");
        }

        using var oriented = ApplyOrigin(decoded, codec.EncodedOrigin);
        var source = oriented ?? decoded;

        using var resized = plan.Action == SizeAction.Resize ? Downscale(source, plan.Width, plan.Height) : null;
        var output = resized ?? source;
        if (output is null)
        {
            throw new InvalidOperationException("Resize failed");
        }

        using var pixmap = output.PeekPixels();
        using var encoded = format switch
        {
            SKEncodedImageFormat.Jpeg => pixmap.Encode(new SKJpegEncoderOptions(quality, SKJpegEncoderDownsample.Downsample420, SKJpegEncoderAlphaOption.Ignore)),
            SKEncodedImageFormat.Png => pixmap.Encode(new SKPngEncoderOptions(SKPngEncoderFilterFlags.AllFilters, 6)),
            SKEncodedImageFormat.Webp => pixmap.Encode(new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossy, quality)),
            _ => null,
        };

        return encoded?.ToArray() ?? throw new InvalidOperationException("Encode failed");
    }

    /// <summary>
    /// Halves with a linear filter while the image is more than twice the target, then finishes
    /// with a Mitchell cubic. Avoids the aliasing a single large cubic step gives.
    /// </summary>
    internal static SKBitmap? Downscale(SKBitmap source, int width, int height)
    {
        SKBitmap? current = null;
        try
        {
            var w = source.Width;
            var h = source.Height;
            while (w / 2 >= width && h / 2 >= height)
            {
                w /= 2;
                h /= 2;
                var next = (current ?? source).Resize(new SKImageInfo(w, h, source.ColorType, source.AlphaType), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
                current?.Dispose();
                current = next ?? throw new InvalidOperationException("Resize failed");
            }

            var final = (current ?? source).Resize(new SKImageInfo(width, height, source.ColorType, source.AlphaType), new SKSamplingOptions(SKCubicResampler.Mitchell));
            return final;
        }
        finally
        {
            current?.Dispose();
        }
    }

    private static SKBitmap? ApplyOrigin(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft)
        {
            return null;
        }

        var swap = SwapsAxes(origin);
        var w = swap ? bitmap.Height : bitmap.Width;
        var h = swap ? bitmap.Width : bitmap.Height;
        var result = new SKBitmap(new SKImageInfo(w, h, bitmap.ColorType, bitmap.AlphaType));
        using var canvas = new SKCanvas(result);
        canvas.SetMatrix(OriginMatrix(origin, bitmap.Width, bitmap.Height));
        canvas.DrawBitmap(bitmap, 0, 0);
        return result;
    }

    private static SKMatrix OriginMatrix(SKEncodedOrigin origin, int w, int h) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
        _ => SKMatrix.Identity,
    };

    private static void ReplaceAtomically(string path, string tempPath, byte[] content, DateTime modifiedUtc, CancellationToken cancellationToken)
    {
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }

            CopyUnixMode(path, tempPath);
            File.SetLastWriteTimeUtc(tempPath, modifiedUtc);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            DeleteQuietly(tempPath);
            throw;
        }

        // Some file systems touch the mtime on rename; set it again on the final file.
        File.SetLastWriteTimeUtc(path, modifiedUtc);
    }

    private static void CopyUnixMode(string from, string to)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.SetUnixFileMode(to, File.GetUnixFileMode(from));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: SMB mounts decide permissions themselves.
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nothing more to do; it is ignored by enumeration anyway.
        }
    }

    private FileResult Log(FileResult result)
    {
        if (result.IsFailure)
        {
            _logger.LogWarning("Jellysquash: {Path} failed: {Error}", result.Path, result.Error);
        }
        else
        {
            _logger.LogDebug(
                "Jellysquash: {Path} [{Category}] {Outcome}: {Width}x{Height} {OriginalBytes} B -> {NewWidth}x{NewHeight} {NewBytes} B",
                result.Path,
                result.Category,
                result.Outcome,
                result.Width,
                result.Height,
                result.OriginalBytes,
                result.NewWidth,
                result.NewHeight,
                result.NewBytes);
        }

        return result;
    }
}
