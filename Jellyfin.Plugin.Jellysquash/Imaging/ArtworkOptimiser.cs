using System;
using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Reporting;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Sources;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace Jellyfin.Plugin.Jellysquash.Imaging;

/// <summary>
/// Examines and optimises one image at a time (design D3-D6).
/// Shared by the scan task, the optimise task and automatic optimising.
/// </summary>
public class ArtworkOptimiser
{
    private static readonly ConcurrentDictionary<string, byte> _inProgress = new(StringComparer.Ordinal);

    private readonly Func<PluginConfiguration> _config;
    private readonly IArtworkRecordUpdater _records;
    private readonly RecentDownloads? _downloads;
    private readonly UserChoices? _choices;
    private readonly ILogger<ArtworkOptimiser> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ArtworkOptimiser"/> class.
    /// </summary>
    /// <param name="config">Returns the current settings (read for every image).</param>
    /// <param name="records">Updates Jellyfin's record after a format change.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="downloads">Recent downloads, to find where an original came from.</param>
    /// <param name="choices">Ignored pictures, which are left alone.</param>
    public ArtworkOptimiser(Func<PluginConfiguration> config, IArtworkRecordUpdater records, ILogger<ArtworkOptimiser> logger, RecentDownloads? downloads = null, UserChoices? choices = null)
    {
        _choices = choices;
        _config = config;
        _records = records;
        _logger = logger;
        _downloads = downloads;
    }

    /// <summary>Gets the effective rule for an image's row.</summary>
    /// <param name="kind">The row.</param>
    /// <returns>The rule.</returns>
    public SizingRule RuleFor(ArtworkKind kind) => _config().GetRule(kind);

    /// <summary>
    /// Scan only: works out what would happen to an image without changing it. Reads only the header.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <returns>The result, with <see cref="FileResult.NewBytes"/> as an estimate.</returns>
    public FileResult Examine(ArtworkImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (PathRules.IsInRecycleBin(image.Path) || PathRules.IsTempFile(image.Path) || _choices?.IsIgnored(image.Path) == true)
        {
            return Log(new FileResult(image, FileOutcome.Excluded));
        }

        try
        {
            var length = new FileInfo(image.Path).Length;
            using var codec = SKCodec.Create(image.Path, out var codecResult);
            if (codec is null)
            {
                return Log(IsVectorFile(image.Path)
                    ? new FileResult(image, FileOutcome.Unsupported, OriginalBytes: length)
                    : new FileResult(image, FileOutcome.Failed, OriginalBytes: length, Error: $"Could not be read ({codecResult})"));
            }

            var (width, height) = OrientedSize(codec);
            var source = codec.EncodedFormat;
            if (!IsSupported(source))
            {
                return Log(new FileResult(image, FileOutcome.Unsupported, width, height, length));
            }

            var rule = RuleFor(image.Kind);
            var (fitWidth, fitHeight) = SizePlanner.Fit(rule.BoxWidth, rule.BoxHeight, width, height);
            var resize = fitWidth < width || fitHeight < height;

            // The header cannot say whether an alpha channel is really used: assume it is.
            var target = rule.Format == OutputFormat.Jpeg && codec.Info.AlphaType != SKAlphaType.Opaque ? OutputFormat.Webp : rule.Format;
            var convert = ToOutput(source) != target && image.Kind != ArtworkKind.Chapter;
            var result = new FileResult(image, FileOutcome.WithinLimits, width, height, length, width, height, length) { TargetBytes = rule.ShrinkOverBytes, NewFormat = ToOutput(source) };
            if (!resize && !convert && length <= rule.ShrinkOverBytes)
            {
                return Log(result);
            }

            var ratio = (double)fitWidth * fitHeight / ((double)width * height);
            var estimate = Math.Min(Math.Min(length, (long)Math.Round(length * ratio)), rule.ShrinkOverBytes);
            return Log(result with { Outcome = FileOutcome.WouldOptimise, NewWidth = fitWidth, NewHeight = fitHeight, NewBytes = estimate, NewFormat = target });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Log(new FileResult(image, FileOutcome.Failed, Error: FileError(ex)));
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
        if (PathRules.IsInRecycleBin(image.Path) || PathRules.IsTempFile(image.Path) || _choices?.IsIgnored(image.Path) == true)
        {
            return Log(new FileResult(image, FileOutcome.Excluded));
        }

        if (!_inProgress.TryAdd(image.Path, 0))
        {
            return Log(new FileResult(image, FileOutcome.Busy));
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

    /// <summary>
    /// Encodes an image at a chosen width and quality without saving it, for the administrator to look at.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="width">Wanted width; the height keeps the shape. Never enlarges.</param>
    /// <param name="quality">JPEG or WebP quality, 1-100 (not used for PNG).</param>
    /// <returns>The attempt.</returns>
    public RecompressAttempt Recompress(ArtworkImage image, int width, int quality)
    {
        ArgumentNullException.ThrowIfNull(image);
        byte[] original;
        try
        {
            original = File.ReadAllBytes(image.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return RecompressAttempt.Failure(FileError(ex));
        }

        using var data = SKData.CreateCopy(original);
        using var codec = SKCodec.Create(data);
        if (codec is null || !IsSupported(codec.EncodedFormat))
        {
            return RecompressAttempt.Failure("Could not be read");
        }

        using var decoded = Decode(codec, out var decodeError);
        if (decoded is null)
        {
            return RecompressAttempt.Failure(decodeError!);
        }

        var rule = RuleFor(image.Kind);
        var source = ToOutput(codec.EncodedFormat);
        var (target, _) = TargetFor(image, rule, source, decoded);
        var newWidth = Math.Clamp(width, 1, decoded.Width);
        var newHeight = newWidth == decoded.Width ? decoded.Height : Math.Max(1, (int)Math.Round((double)decoded.Height * newWidth / decoded.Width, MidpointRounding.AwayFromZero));
        byte[] content;
        try
        {
            // A chosen quality means lossy, also for WebP that would otherwise be lossless.
            content = EncodeAt(decoded, newWidth, newHeight, target, Math.Clamp(quality, 1, 100), lossless: false);
        }
        catch (InvalidOperationException ex)
        {
            return RecompressAttempt.Failure(ex.Message);
        }

        return new RecompressAttempt(newWidth, newHeight, content, target, rule.ShrinkOverBytes, Convert.ToHexString(SHA256.HashData(original)), decoded.Width, decoded.Height, original.LongLength, null);
    }

    /// <summary>
    /// Saves a recompression the administrator approved. It must be under the size limit, and the file
    /// must still be the one that was previewed.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="width">The previewed width.</param>
    /// <param name="quality">The previewed quality.</param>
    /// <param name="stamp">The previewed <see cref="RecompressAttempt.Stamp"/>.</param>
    /// <param name="cancellationToken">Cancellation token, honoured before the file is replaced.</param>
    /// <returns>The result.</returns>
    public FileResult SaveRecompressed(ArtworkImage image, int width, int quality, string stamp, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!_inProgress.TryAdd(image.Path, 0))
        {
            return Log(new FileResult(image, FileOutcome.Busy));
        }

        try
        {
            var attempt = Recompress(image, width, quality);
            if (attempt.Error is not null)
            {
                return Log(new FileResult(image, FileOutcome.Failed, Error: attempt.Error));
            }

            if (!string.Equals(attempt.Stamp, stamp, StringComparison.Ordinal))
            {
                return Log(new FileResult(image, FileOutcome.Failed, Error: "The picture changed since the preview. Try again."));
            }

            if (!attempt.Met)
            {
                return Log(new FileResult(image, FileOutcome.Failed, Error: "Still over the size limit"));
            }

            using var codec = SKCodec.Create(image.Path);
            var source = ToOutput(codec.EncodedFormat);
            var newPath = attempt.Format == source ? null : Path.ChangeExtension(image.Path, ExtensionOf(attempt.Format));
            var result = new FileResult(image, FileOutcome.Optimised, attempt.OriginalWidth, attempt.OriginalHeight, attempt.OriginalBytes, attempt.Width, attempt.Height, attempt.Content.LongLength)
            {
                NewPath = newPath,
                NewFormat = attempt.Format,
                TargetBytes = attempt.TargetBytes,
            };
            try
            {
                if (newPath is null)
                {
                    ReplaceAtomically(image.Path, attempt.Content, cancellationToken);
                    UpdateRecord(image, attempt.Width, attempt.Height);
                }
                else
                {
                    WriteConverted(image, newPath, attempt.Content, attempt.Width, attempt.Height, cancellationToken);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Log(result with { Outcome = FileOutcome.Failed, Error = FileError(ex), NewPath = null });
            }

            return Log(result);
        }
        finally
        {
            _inProgress.TryRemove(image.Path, out _);
        }
    }

    internal static bool IsSupported(SKEncodedImageFormat format)
        => format is SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp;

    internal static OutputFormat ToOutput(SKEncodedImageFormat format) => format switch
    {
        SKEncodedImageFormat.Png => OutputFormat.Png,
        SKEncodedImageFormat.Webp => OutputFormat.Webp,
        _ => OutputFormat.Jpeg,
    };

    internal static string ExtensionOf(OutputFormat format) => format switch
    {
        OutputFormat.Png => ".png",
        OutputFormat.Webp => ".webp",
        _ => ".jpg",
    };

    /// <summary>Whether every pixel is fully opaque.</summary>
    internal static bool IsOpaque(SKBitmap bitmap)
    {
        if (bitmap.AlphaType == SKAlphaType.Opaque)
        {
            return true;
        }

        var pixels = bitmap.GetPixelSpan();
        var bpp = bitmap.BytesPerPixel;
        if (bpp != 4)
        {
            return false;
        }

        // RGBA_8888 and BGRA_8888 both keep alpha in the 4th byte.
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 255)
            {
                return false;
            }
        }

        return true;
    }

    private static string FileError(Exception ex) => ex switch
    {
        FileNotFoundException or DirectoryNotFoundException => "File not found",
        UnauthorizedAccessException => "No permission to read or write the file",
        _ => ex.Message,
    };

    private static bool IsVectorFile(string path) => path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets the size after the EXIF orientation.</summary>
    /// <param name="codec">The codec.</param>
    /// <returns>The width and height.</returns>
    internal static (int Width, int Height) OrientedSizeOf(SKCodec codec) => OrientedSize(codec);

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
        byte[] original;
        try
        {
            // One large read: cheap over SMB, unlike Skia's 1 KB reads.
            original = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileResult(image, FileOutcome.Failed, Error: FileError(ex));
        }

        using var data = SKData.CreateCopy(original);
        using var codec = SKCodec.Create(data);
        if (codec is null)
        {
            return IsVectorFile(path)
                ? new FileResult(image, FileOutcome.Unsupported, OriginalBytes: original.LongLength)
                : new FileResult(image, FileOutcome.Failed, OriginalBytes: original.LongLength, Error: "Could not be read");
        }

        var (width, height) = OrientedSize(codec);
        var length = original.LongLength;
        var rule = RuleFor(image.Kind);
        var sourceFormat = codec.EncodedFormat;
        var baseResult = new FileResult(image, FileOutcome.WithinLimits, width, height, length, width, height, length) { TargetBytes = rule.ShrinkOverBytes, SourceUrl = _downloads?.Find(original) };
        if (!IsSupported(sourceFormat))
        {
            return baseResult with { Outcome = FileOutcome.Unsupported };
        }

        var source = ToOutput(sourceFormat);
        var (fitWidth, fitHeight) = SizePlanner.Fit(rule.BoxWidth, rule.BoxHeight, width, height);
        var resize = fitWidth < width || fitHeight < height;
        var small = length <= rule.ShrinkOverBytes;
        baseResult = baseResult with { NewFormat = source };
        if (!resize && small && source == rule.Format)
        {
            return baseResult;
        }

        cancellationToken.ThrowIfCancellationRequested();

        using var decoded = Decode(codec, out var decodeError);
        if (decoded is null)
        {
            return baseResult with { Outcome = FileOutcome.Failed, Error = decodeError };
        }

        var (target, newPath) = TargetFor(image, rule, source, decoded);

        if (!resize && small && target == source)
        {
            return baseResult;
        }

        var lossless = target == OutputFormat.Webp && (rule.LosslessWebp || source == OutputFormat.Png);
        byte[] best;
        int bestWidth = fitWidth, bestHeight = fitHeight;
        try
        {
            best = EncodeAt(decoded, fitWidth, fitHeight, target, rule.Quality, lossless);
            var floor = SizePlanner.Floor(fitWidth, fitHeight, rule.MinScalePercent);
            var (w, h) = (fitWidth, fitHeight);
            var bytes = best.LongLength;
            for (var attempt = 1; attempt <= SizePlanner.MaxShrinkAttempts; attempt++)
            {
                var next = SizePlanner.NextShrink(w, h, bytes, rule.ShrinkOverBytes, floor, attempt);
                if (next is null)
                {
                    break;
                }

                cancellationToken.ThrowIfCancellationRequested();
                (w, h) = next.Value;
                var encoded = EncodeAt(decoded, w, h, target, rule.Quality, lossless);
                bytes = encoded.LongLength;
                if (bytes < best.LongLength)
                {
                    (best, bestWidth, bestHeight) = (encoded, w, h);
                }
            }
        }
        catch (InvalidOperationException ex)
        {
            return baseResult with { Outcome = FileOutcome.Failed, Error = ex.Message };
        }

        var resized = bestWidth < width || bestHeight < height;
        var result = baseResult with { NewWidth = bestWidth, NewHeight = bestHeight, NewBytes = best.LongLength, NewFormat = target };
        if (!SizePlanner.ShouldReplace(resized || newPath is not null, rule.MinSavingPercent, length, best.LongLength))
        {
            return result with { Outcome = FileOutcome.NotSmaller, NewFormat = source, OverTarget = length > rule.ShrinkOverBytes };
        }

        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            if (newPath is null)
            {
                ReplaceAtomically(path, best, cancellationToken);
                UpdateRecord(image, bestWidth, bestHeight);
            }
            else
            {
                WriteConverted(image, newPath, best, bestWidth, bestHeight, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return result with { Outcome = FileOutcome.Failed, Error = FileError(ex), NewFormat = source };
        }

        return result with { Outcome = FileOutcome.Optimised, NewPath = newPath, OverTarget = best.LongLength > rule.ShrinkOverBytes };
    }

    /// <summary>The output format, and the new path when it changes.</summary>
    private (OutputFormat Target, string? NewPath) TargetFor(ArtworkImage image, SizingRule rule, OutputFormat source, SKBitmap decoded)
    {
        // Chapter images keep their format. Transparent images are never saved as JPEG (design D3).
        var target = image.Kind == ArtworkKind.Chapter ? source
            : rule.Format == OutputFormat.Jpeg && !IsOpaque(decoded) ? OutputFormat.Webp : rule.Format;
        if (target == source)
        {
            return (target, null);
        }

        var newPath = Path.ChangeExtension(image.Path, ExtensionOf(target));
        if (File.Exists(newPath))
        {
            // Never overwrite another file: keep the current format instead.
            _logger.LogDebug("Jellysquash: {Path} kept as {Format}: {NewPath} already exists", image.Path, source, newPath);
            return (source, null);
        }

        return (target, newPath);
    }

    /// <summary>Writes the new file, points Jellyfin at it, then deletes the old file (design D6).</summary>
    private void WriteConverted(ArtworkImage image, string newPath, byte[] content, int width, int height, CancellationToken cancellationToken)
    {
        var tempPath = PathRules.TempPathFor(newPath);
        DeleteQuietly(tempPath);
        try
        {
            WriteFile(tempPath, content);
            CopyUnixMode(image.Path, tempPath);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(tempPath, newPath, overwrite: false);
        }
        catch
        {
            DeleteQuietly(tempPath);
            throw;
        }

        try
        {
            _records.Update(image, newPath, width, height);
        }
        catch (Exception ex)
        {
            DeleteQuietly(newPath);
            throw new IOException("Could not update Jellyfin's record: " + ex.Message, ex);
        }

        // Jellyfin now uses the new file. If this delete fails, both files exist and nothing is lost.
        DeleteQuietly(image.Path);
    }

    /// <summary>
    /// Gives Jellyfin the replaced file's new date and size, so its image tag changes and
    /// clients fetch the smaller file. The file is already replaced, so a failure is only logged:
    /// Jellyfin then notices the new date at its next refresh of the item.
    /// </summary>
    private void UpdateRecord(ArtworkImage image, int width, int height)
    {
        if (image.ItemId == Guid.Empty)
        {
            return;
        }

        try
        {
            _records.Update(image, null, width, height);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Jellysquash: {Path} was optimised but Jellyfin's record of it could not be updated", image.Path);
        }
    }

    /// <summary>Decodes and applies the EXIF orientation.</summary>
    internal static SKBitmap? Decode(SKCodec codec, out string? error)
    {
        var info = codec.Info;
        var decodeInfo = new SKImageInfo(info.Width, info.Height, SKImageInfo.PlatformColorType, info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
        var decoded = new SKBitmap(decodeInfo);
        var decodeResult = codec.GetPixels(decodeInfo, decoded.GetPixels());
        if (decodeResult != SKCodecResult.Success)
        {
            decoded.Dispose();
            error = $"Could not be read ({decodeResult})";
            return null;
        }

        error = null;
        var oriented = ApplyOrigin(decoded, codec.EncodedOrigin);
        if (oriented is null)
        {
            return decoded;
        }

        decoded.Dispose();
        return oriented;
    }

    internal static byte[] EncodeAt(SKBitmap source, int width, int height, OutputFormat format, int quality, bool lossless)
    {
        using var resized = width < source.Width || height < source.Height ? Downscale(source, width, height) : null;
        var output = resized ?? source;
        using var pixmap = output.PeekPixels();
        using var encoded = format switch
        {
            OutputFormat.Jpeg => pixmap.Encode(new SKJpegEncoderOptions(quality, SKJpegEncoderDownsample.Downsample420, SKJpegEncoderAlphaOption.Ignore)),
            OutputFormat.Png => pixmap.Encode(new SKPngEncoderOptions(SKPngEncoderFilterFlags.AllFilters, 6)),
            _ => pixmap.Encode(lossless
                ? new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossless, 75)
                : new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossy, quality)),
        };

        return encoded?.ToArray() ?? throw new InvalidOperationException("Could not be saved");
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

    private static void WriteFile(string path, byte[] content)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20);
        stream.Write(content);
        stream.Flush(flushToDisk: true);
    }

    private static void ReplaceAtomically(string path, byte[] content, CancellationToken cancellationToken)
    {
        var tempPath = PathRules.TempPathFor(path);
        DeleteQuietly(tempPath); // stale temp from an interrupted run
        try
        {
            WriteFile(tempPath, content);
            CopyUnixMode(path, tempPath);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            DeleteQuietly(tempPath);
            throw;
        }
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
                "Jellysquash: {Path} [{Kind}] {Outcome}: {Width}x{Height} {OriginalBytes} B -> {NewWidth}x{NewHeight} {NewBytes} B {Format}",
                result.Path,
                result.Kind,
                result.Outcome,
                result.Width,
                result.Height,
                result.OriginalBytes,
                result.NewWidth,
                result.NewHeight,
                result.NewBytes,
                result.NewFormat);
        }

        return result;
    }
}
