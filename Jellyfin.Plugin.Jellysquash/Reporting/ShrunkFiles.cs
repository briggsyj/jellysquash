using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Sources;

namespace Jellyfin.Plugin.Jellysquash.Reporting;

/// <summary>One image Jellysquash made smaller.</summary>
/// <param name="Kind">Row.</param>
/// <param name="ItemId">Library item.</param>
/// <param name="ItemName">Item name.</param>
/// <param name="OriginalWidth">Width before shrinking, 0 when unknown (estimated).</param>
/// <param name="OriginalHeight">Height before shrinking, 0 when unknown.</param>
/// <param name="Width">Width now.</param>
/// <param name="Height">Height now.</param>
/// <param name="Estimated">Shrunk by 0.1 or 0.2, which kept no record: guessed from its size sitting exactly at a known limit.</param>
/// <param name="TriedBoxWidth">Box width of the last download attempt that found nothing larger, 0 if never tried.</param>
public sealed record ShrunkEntry(ArtworkKind Kind, Guid ItemId, string ItemName, int OriginalWidth, int OriginalHeight, int Width, int Height, bool Estimated, int TriedBoxWidth = 0);

/// <summary>An image that is smaller than the current limits allow and could be downloaded again.</summary>
/// <param name="Path">File path.</param>
/// <param name="Entry">The record.</param>
public sealed record RedownloadCandidate(string Path, ShrunkEntry Entry);

/// <summary>
/// Remembers which images Jellysquash shrank and how big they were, so a move to larger
/// limits can offer to download them again (spec artwork-redownload).
/// </summary>
public class ShrunkFiles
{
    /// <summary>File name of the saved records.</summary>
    public const string FileName = "jellysquash-shrunk.json";

    /// <summary>An image counts as smaller than the limits only when the limits allow at least this much more width (percent).</summary>
    public const int MinGainPercent = 5;

    private readonly Func<string> _folder;
    private readonly object _lock = new();
    private Dictionary<string, ShrunkEntry>? _entries;
    private bool _dirty;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShrunkFiles"/> class.
    /// </summary>
    /// <param name="folder">Returns the folder to keep the records in.</param>
    /// <param name="sources">Where originals came from; recorded alongside.</param>
    public ShrunkFiles(Func<string> folder, ArtworkSources? sources = null)
    {
        _folder = folder;
        Sources = sources ?? new ArtworkSources(folder);
    }

    /// <summary>Gets where originals came from.</summary>
    public ArtworkSources Sources { get; }

    private string FilePath => Path.Combine(_folder(), FileName);

    private Dictionary<string, ShrunkEntry> Entries
    {
        get
        {
            if (_entries is null)
            {
                var loaded = JsonFile.Load<Dictionary<string, ShrunkEntry>>(FilePath);
                _entries = new Dictionary<string, ShrunkEntry>(loaded ?? [], StringComparer.Ordinal);
            }

            return _entries;
        }
    }

    /// <summary>Records what one result means for the shrunk list.</summary>
    /// <param name="result">The result.</param>
    /// <param name="rule">The rule the result was made with.</param>
    public void Record(FileResult result, SizingRule rule)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(rule);
        Sources.Record(result);
        if (result.Kind == ArtworkKind.Chapter || result.Image.ItemId == Guid.Empty || result.Width <= 0 || result.Height <= 0)
        {
            // Chapter images come from the video, not from a provider: nothing to download.
            return;
        }

        lock (_lock)
        {
            var entries = Entries;
            entries.TryGetValue(result.Path, out var existing);
            if (result.Replaced)
            {
                var shrank = result.NewWidth < result.Width || result.NewHeight < result.Height;
                entries.Remove(result.Path);
                if (shrank || existing is not null)
                {
                    // Keep the first original size when an image is shrunk again.
                    entries[result.CurrentPath] = new ShrunkEntry(
                        result.Kind,
                        result.Image.ItemId,
                        result.Image.ItemName,
                        existing?.OriginalWidth ?? result.Width,
                        existing?.OriginalHeight ?? result.Height,
                        result.NewWidth,
                        result.NewHeight,
                        existing?.Estimated ?? false);
                }

                _dirty = true;
            }
            else if (existing is null && result.Outcome is FileOutcome.WithinLimits or FileOutcome.NotSmaller && AtKnownLimit(result.Kind, result.Width, result.Height) && Gain(rule, 0, 0, result.Width, result.Height))
            {
                entries[result.Path] = new ShrunkEntry(result.Kind, result.Image.ItemId, result.Image.ItemName, 0, 0, result.Width, result.Height, true);
                _dirty = true;
            }
            else if (existing is not null && (existing.Width != result.Width || existing.Height != result.Height))
            {
                // The file was replaced by something else (a new download, an upload): forget it.
                entries.Remove(result.Path);
                _dirty = true;
            }
        }
    }

    /// <summary>Notes that a download found nothing larger, so it is not offered again for these limits.</summary>
    /// <param name="path">File path.</param>
    /// <param name="boxWidth">Box width at the time.</param>
    public void MarkTried(string path, int boxWidth)
    {
        lock (_lock)
        {
            if (Entries.TryGetValue(path, out var e))
            {
                Entries[path] = e with { TriedBoxWidth = Math.Max(e.TriedBoxWidth, boxWidth) };
                _dirty = true;
            }
        }
    }

    /// <summary>Forgets an image, after it was downloaded again.</summary>
    /// <param name="path">File path.</param>
    public void Forget(string path)
    {
        Sources.Forget(path);
        lock (_lock)
        {
            _dirty |= Entries.Remove(path);
        }
    }

    /// <summary>Lists images smaller than the current limits allow.</summary>
    /// <param name="config">Current settings.</param>
    /// <param name="fileExists">Checks a file exists (for tests).</param>
    /// <returns>The candidates.</returns>
    public IReadOnlyList<RedownloadCandidate> Candidates(PluginConfiguration config, Func<string, bool>? fileExists = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        fileExists ??= File.Exists;
        List<KeyValuePair<string, ShrunkEntry>> copy;
        lock (_lock)
        {
            copy = [.. Entries];
        }

        return copy
            .Where(kv =>
            {
                var rule = config.GetRule(kv.Value.Kind);
                var box = rule.BoxWidth > 0 ? rule.BoxWidth : int.MaxValue;
                return box > kv.Value.TriedBoxWidth && Gain(rule, kv.Value.OriginalWidth, kv.Value.OriginalHeight, kv.Value.Width, kv.Value.Height) && fileExists(kv.Key);
            })
            .Select(kv => new RedownloadCandidate(kv.Key, kv.Value))
            .ToList();
    }

    /// <summary>Writes changes to disk.</summary>
    public void Flush()
    {
        Sources.Flush();
        Dictionary<string, ShrunkEntry> copy;
        lock (_lock)
        {
            if (!_dirty || _entries is null)
            {
                return;
            }

            _dirty = false;
            copy = new Dictionary<string, ShrunkEntry>(_entries, StringComparer.Ordinal);
        }

        JsonFile.Save(FilePath, copy);
    }

    /// <summary>Checks whether the limits allow a noticeably larger image than the current one.</summary>
    /// <param name="rule">Current rule.</param>
    /// <param name="originalWidth">Original width, 0 when unknown.</param>
    /// <param name="originalHeight">Original height, 0 when unknown.</param>
    /// <param name="width">Width now.</param>
    /// <param name="height">Height now.</param>
    /// <returns><c>true</c> when a download could bring back at least <see cref="MinGainPercent"/> more width.</returns>
    internal static bool Gain(SizingRule rule, int originalWidth, int originalHeight, int width, int height)
    {
        int allowed;
        if (originalWidth > 0 && originalHeight > 0)
        {
            allowed = SizePlanner.Fit(rule.BoxWidth, rule.BoxHeight, originalWidth, originalHeight).Width;
        }
        else
        {
            // Unknown original: assume the provider has one at least as large as the limits.
            var scale = double.MaxValue;
            if (rule.BoxWidth > 0)
            {
                scale = Math.Min(scale, (double)rule.BoxWidth / width);
            }

            if (rule.BoxHeight > 0)
            {
                scale = Math.Min(scale, (double)rule.BoxHeight / height);
            }

            if (scale == double.MaxValue)
            {
                return true;
            }

            allowed = (int)Math.Round(width * scale);
        }

        return allowed * 100L >= width * (100L + MinGainPercent);
    }

    /// <summary>Checks whether a size sits exactly at a limit some preset or 0.1/0.2 default used.</summary>
    /// <param name="kind">Row.</param>
    /// <param name="width">Width.</param>
    /// <param name="height">Height.</param>
    /// <returns><c>true</c> when it does.</returns>
    internal static bool AtKnownLimit(ArtworkKind kind, int width, int height)
    {
        var info = KindInfo.For(kind);
        return Presets.All.Any(p =>
        {
            var w = p.For(kind).MaxWidth;
            if (width == w)
            {
                return true;
            }

            return info.HasRatio && height == (int)Math.Round((double)w * info.RatioHeight / info.RatioWidth);
        });
    }
}
