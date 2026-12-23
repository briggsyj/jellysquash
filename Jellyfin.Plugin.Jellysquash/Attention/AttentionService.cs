using System;
using System.IO;
using System.Threading;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Reporting;
using Jellyfin.Plugin.Jellysquash.Rules;
using SkiaSharp;

namespace Jellyfin.Plugin.Jellysquash.Attention;

/// <summary>The picture now in use, and a starting point for recompressing it.</summary>
/// <param name="Width">Width.</param>
/// <param name="Height">Height.</param>
/// <param name="Bytes">File size.</param>
/// <param name="TargetBytes">The row's "Shrink if over" size.</param>
/// <param name="SuggestedWidth">A width likely to fit under the limit.</param>
/// <param name="Quality">The row's quality.</param>
/// <param name="HasQuality">Whether quality changes the result (not for PNG).</param>
/// <param name="Picture">The picture, as a data URL.</param>
public sealed record CurrentPicture(int Width, int Height, long Bytes, long TargetBytes, int SuggestedWidth, int Quality, bool HasQuality, string Picture);

/// <summary>A recompression to look at.</summary>
/// <param name="Met">Whether it is under the size limit.</param>
/// <param name="Width">Width.</param>
/// <param name="Height">Height.</param>
/// <param name="Bytes">File size.</param>
/// <param name="TargetBytes">The size limit.</param>
/// <param name="Format">File format.</param>
/// <param name="Stamp">Sent back to save exactly this.</param>
/// <param name="Picture">The picture as a data URL, only when under the limit.</param>
public sealed record PicturePreview(bool Met, int Width, int Height, long Bytes, long TargetBytes, string Format, string Stamp, string? Picture);

/// <summary>Thrown when an action on a Needs attention entry cannot be done; the message is shown.</summary>
public class AttentionException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="AttentionException"/> class.</summary>
    public AttentionException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AttentionException"/> class.</summary>
    /// <param name="message">Why.</param>
    public AttentionException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AttentionException"/> class.</summary>
    /// <param name="message">Why.</param>
    /// <param name="innerException">Cause.</param>
    public AttentionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// What an administrator can do about a picture under Needs attention: ignore it, or recompress it
/// at a chosen width and quality, look at the result and save it (spec artwork-attention).
/// Only files on the list can be acted on.
/// </summary>
public class AttentionService
{
    private readonly ArtworkOptimiser _optimiser;
    private readonly ActivityStore _activity;
    private readonly CheckedFiles _checked;
    private readonly ShrunkFiles _shrunk;
    private readonly UserChoices _choices;
    private readonly IArtworkLocator _locator;

    /// <summary>
    /// Initializes a new instance of the <see cref="AttentionService"/> class.
    /// </summary>
    /// <param name="optimiser">Optimiser.</param>
    /// <param name="activity">Activity store.</param>
    /// <param name="checkedFiles">Files already checked.</param>
    /// <param name="shrunk">Shrunk images.</param>
    /// <param name="choices">Ignored and hand-recompressed images.</param>
    /// <param name="locator">Finds library images.</param>
    public AttentionService(ArtworkOptimiser optimiser, ActivityStore activity, CheckedFiles checkedFiles, ShrunkFiles shrunk, UserChoices choices, IArtworkLocator locator)
    {
        _optimiser = optimiser;
        _activity = activity;
        _checked = checkedFiles;
        _shrunk = shrunk;
        _choices = choices;
        _locator = locator;
    }

    /// <summary>Stops listing a picture, and leaves it alone until it changes.</summary>
    /// <param name="path">File path.</param>
    public void Ignore(string path)
    {
        var entry = Entry(path);
        if (!File.Exists(entry.Path))
        {
            throw new AttentionException("File not found");
        }

        _choices.Ignore(entry);
        _activity.Dismiss(entry.Path);
        _activity.Flush();
    }

    /// <summary>Lists an ignored picture again.</summary>
    /// <param name="path">File path.</param>
    public void Restore(string path)
    {
        var entry = _choices.Restore(path) ?? throw new AttentionException("This picture is not ignored");
        _activity.Restore(entry);
        _activity.Flush();
    }

    /// <summary>Gets the picture now in use.</summary>
    /// <param name="path">File path.</param>
    /// <returns>The picture.</returns>
    public CurrentPicture Current(string path)
    {
        var entry = Entry(path);
        var image = _locator.Locate(entry);
        var rule = _optimiser.RuleFor(image.Kind);

        // Encoding at full width tells the size, format and limit without changing anything.
        var attempt = Check(_optimiser.Recompress(image, int.MaxValue, rule.Quality));
        var content = File.ReadAllBytes(image.Path);
        using var data = SKData.CreateCopy(content);
        using var codec = SKCodec.Create(data) ?? throw new AttentionException("Could not be read");

        var scale = Math.Min(1d, Math.Sqrt((double)attempt.TargetBytes / Math.Max(1, attempt.Content.LongLength)) * 0.95);
        return new CurrentPicture(
            attempt.OriginalWidth,
            attempt.OriginalHeight,
            attempt.OriginalBytes,
            attempt.TargetBytes,
            Math.Max(1, (int)(attempt.OriginalWidth * scale)),
            rule.Quality,
            attempt.Format != OutputFormat.Png,
            DataUrl(ArtworkOptimiser.ToOutput(codec.EncodedFormat), content));
    }

    /// <summary>Recompresses without saving.</summary>
    /// <param name="path">File path.</param>
    /// <param name="width">Width.</param>
    /// <param name="quality">Quality.</param>
    /// <returns>The preview.</returns>
    public PicturePreview Preview(string path, int width, int quality)
    {
        var attempt = Check(_optimiser.Recompress(_locator.Locate(Entry(path)), width, quality));
        return new PicturePreview(
            attempt.Met,
            attempt.Width,
            attempt.Height,
            attempt.Content.LongLength,
            attempt.TargetBytes,
            attempt.Format.ToString(),
            attempt.Stamp,
            attempt.Met ? DataUrl(attempt.Format, attempt.Content) : null);
    }

    /// <summary>Saves an approved preview.</summary>
    /// <param name="path">File path.</param>
    /// <param name="width">Previewed width.</param>
    /// <param name="quality">Previewed quality.</param>
    /// <param name="stamp">Previewed stamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public void Save(string path, int width, int quality, string stamp, CancellationToken cancellationToken)
    {
        var image = _locator.Locate(Entry(path));
        var result = _optimiser.SaveRecompressed(image, width, quality, stamp, cancellationToken);
        if (!result.Replaced)
        {
            throw new AttentionException(result.Error ?? "The picture is being processed. Try again.");
        }

        var rule = _optimiser.RuleFor(image.Kind);
        _checked.Record(result, rule.Hash);
        _activity.Record(result, ProcessedBy.Manual);
        _shrunk.Record(result, rule);
        _choices.Recompressed(result.CurrentPath);
        _checked.Flush();
        _activity.Flush();
        _shrunk.Flush();
    }

    private static RecompressAttempt Check(RecompressAttempt attempt)
        => attempt.Error is null ? attempt : throw new AttentionException(attempt.Error);

    private static string DataUrl(OutputFormat format, byte[] content)
    {
        var type = format switch
        {
            OutputFormat.Png => "png",
            OutputFormat.Webp => "webp",
            _ => "jpeg",
        };
        return "data:image/" + type + ";base64," + Convert.ToBase64String(content);
    }

    private AttentionEntry Entry(string path)
        => (string.IsNullOrEmpty(path) ? null : _activity.Attention(path)) ?? throw new AttentionException("This picture is no longer under Needs attention");
}
