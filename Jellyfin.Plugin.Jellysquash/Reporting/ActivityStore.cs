using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Rules;

namespace Jellyfin.Plugin.Jellysquash.Reporting;

/// <summary>How an image was processed.</summary>
public enum ProcessedBy
{
    /// <summary>Optimised automatically when Jellyfin saved it.</summary>
    Automatic,

    /// <summary>The "Optimise artwork" task.</summary>
    OptimiseTask,

    /// <summary>The "Scan artwork" task (failures only).</summary>
    ScanTask,

    /// <summary>"Download artwork again" after a move to larger limits.</summary>
    Redownload,

    /// <summary>Recompressed by hand from Needs attention.</summary>
    Manual,
}

/// <summary>One processed image in Recent activity.</summary>
/// <param name="Path">File path now in use.</param>
/// <param name="Kind">Row.</param>
/// <param name="Source">How it was processed.</param>
/// <param name="Bytes">Size before.</param>
/// <param name="NewBytes">Size after.</param>
/// <param name="Error">Error, when it failed.</param>
/// <param name="TimeUtc">When.</param>
public sealed record ActivityEntry(string Path, ArtworkKind Kind, ProcessedBy Source, long Bytes, long NewBytes, string? Error, DateTime TimeUtc);

/// <summary>One image under Needs attention.</summary>
/// <param name="Path">File path.</param>
/// <param name="Kind">Row.</param>
/// <param name="ItemId">Item to open.</param>
/// <param name="ItemName">Item name.</param>
/// <param name="Error">Why it failed, or <c>null</c> when over target.</param>
/// <param name="Bytes">Size of the file now in use.</param>
/// <param name="TargetBytes">Its "Shrink if over" size.</param>
/// <param name="TimeUtc">When.</param>
public sealed record AttentionEntry(string Path, ArtworkKind Kind, Guid ItemId, string ItemName, string? Error, long Bytes, long TargetBytes, DateTime TimeUtc);

/// <summary>What one optimised file saves now.</summary>
/// <param name="OriginalBytes">Size of the first original, before Jellysquash changed it.</param>
/// <param name="Bytes">Size now.</param>
public sealed record FileSaving(long OriginalBytes, long Bytes);

/// <summary>Saved activity: running totals, recent images and images that need attention.</summary>
public sealed class ActivityData
{
    /// <summary>Gets or sets the images optimised since install.</summary>
    public long ImagesOptimised { get; set; }

    /// <summary>Gets or sets the bytes saved since install.</summary>
    public long BytesSaved { get; set; }

    /// <summary>Gets or sets what each optimised file in the library saves now, by path.</summary>
    public Dictionary<string, FileSaving> Savings { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the bytes saved before per-file savings were kept (0.3 and earlier); can't be checked against the library.</summary>
    public long LegacyBytesSaved { get; set; }

    /// <summary>Gets or sets the images optimised before per-file savings were kept.</summary>
    public long LegacyImages { get; set; }

    /// <summary>Gets or sets a value indicating whether <see cref="Savings"/> is kept (set once, when older totals move to the legacy fields).</summary>
    public bool SavingsTracked { get; set; }

    /// <summary>Gets the space the library saves now: every optimised file still in place, plus older totals.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public long LibraryBytesSaved => LegacyBytesSaved + Savings.Values.Sum(s => Math.Max(0, s.OriginalBytes - s.Bytes));

    /// <summary>Gets the number of optimised files in the library now, plus older totals.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public long LibraryImages => LegacyImages + Savings.Count;

    /// <summary>Gets or sets the most recent images, newest first.</summary>
    public List<ActivityEntry> Recent { get; set; } = [];

    /// <summary>Gets or sets the images that failed or are over target, by path.</summary>
    public Dictionary<string, AttentionEntry> NeedsAttention { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Keeps "Saved so far", "Recent activity" and "Needs attention" (spec artwork-reporting, design D10).
/// </summary>
public class ActivityStore
{
    /// <summary>File name in the data folder.</summary>
    public const string FileName = "jellysquash-activity.json";

    /// <summary>Images kept in Recent activity.</summary>
    public const int RecentCount = 20;

    /// <summary>Most images kept under Needs attention.</summary>
    public const int MaxAttention = 1000;

    private readonly Func<string> _folder;
    private readonly Func<DateTime> _now;
    private readonly object _lock = new();
    private ActivityData? _data;
    private bool _dirty;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActivityStore"/> class.
    /// </summary>
    /// <param name="folder">Returns the plugin's data folder.</param>
    /// <param name="now">Clock (UTC), for tests.</param>
    public ActivityStore(Func<string> folder, Func<DateTime>? now = null)
    {
        _folder = folder;
        _now = now ?? (() => DateTime.UtcNow);
    }

    private string FilePath => Path.Combine(_folder(), FileName);

    /// <summary>Records one result.</summary>
    /// <param name="result">The result.</param>
    /// <param name="source">How it was processed.</param>
    public void Record(FileResult result, ProcessedBy source)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Outcome is FileOutcome.Unchanged or FileOutcome.Busy or FileOutcome.Excluded or FileOutcome.WouldOptimise)
        {
            return;
        }

        lock (_lock)
        {
            var data = Data;
            var now = _now();
            if (result.Replaced)
            {
                data.ImagesOptimised++;
                data.BytesSaved += Math.Max(0, result.OriginalBytes - result.NewBytes);

                // An image optimised again keeps its first original size, so it is never counted twice.
                var original = data.Savings.TryGetValue(result.Path, out var earlier) ? earlier.OriginalBytes : result.OriginalBytes;
                data.Savings.Remove(result.Path);
                data.Savings[result.CurrentPath] = new FileSaving(original, result.NewBytes);
            }

            if (source != ProcessedBy.ScanTask && (result.Replaced || result.IsFailure))
            {
                data.Recent.Insert(0, new ActivityEntry(result.CurrentPath, result.Kind, source, result.OriginalBytes, result.Replaced ? result.NewBytes : result.OriginalBytes, result.Error, now));
                if (data.Recent.Count > RecentCount)
                {
                    data.Recent.RemoveRange(RecentCount, data.Recent.Count - RecentCount);
                }
            }

            data.NeedsAttention.Remove(result.Path);
            if (result.NewPath is not null)
            {
                data.NeedsAttention.Remove(result.NewPath);
            }

            if (result.NeedsAttention && data.NeedsAttention.Count < MaxAttention)
            {
                data.NeedsAttention[result.CurrentPath] = new AttentionEntry(
                    result.CurrentPath,
                    result.Kind,
                    result.Image.ItemId,
                    result.Image.ItemName,
                    result.Error,
                    result.CurrentBytes,
                    result.TargetBytes,
                    now);
            }

            _dirty = true;
        }
    }

    /// <summary>Forgets a file's saving, after it was replaced by a new download.</summary>
    /// <param name="path">File path.</param>
    public void Forget(string path)
    {
        lock (_lock)
        {
            _dirty |= Data.Savings.Remove(path);
        }
    }

    /// <summary>Gets one image under Needs attention.</summary>
    /// <param name="path">File path.</param>
    /// <returns>The entry, or <c>null</c>.</returns>
    public AttentionEntry? Attention(string path)
    {
        lock (_lock)
        {
            return Data.NeedsAttention.GetValueOrDefault(path);
        }
    }

    /// <summary>Takes an image off Needs attention.</summary>
    /// <param name="path">File path.</param>
    public void Dismiss(string path)
    {
        lock (_lock)
        {
            _dirty |= Data.NeedsAttention.Remove(path);
        }
    }

    /// <summary>Puts an image back under Needs attention.</summary>
    /// <param name="entry">The entry.</param>
    public void Restore(AttentionEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (_lock)
        {
            Data.NeedsAttention[entry.Path] = entry;
            _dirty = true;
        }
    }

    /// <summary>A copy of the activity, without images whose file is gone.</summary>
    /// <returns>The activity.</returns>
    public ActivityData Snapshot()
    {
        lock (_lock)
        {
            var data = Data;
            foreach (var gone in data.NeedsAttention.Keys.Where(p => !File.Exists(p)).ToList())
            {
                data.NeedsAttention.Remove(gone);
                _dirty = true;
            }

            foreach (var gone in data.Savings.Keys.Where(p => !File.Exists(p)).ToList())
            {
                data.Savings.Remove(gone);
                _dirty = true;
            }

            return new ActivityData
            {
                ImagesOptimised = data.ImagesOptimised,
                BytesSaved = data.BytesSaved,
                Recent = [.. data.Recent],
                NeedsAttention = new Dictionary<string, AttentionEntry>(data.NeedsAttention, StringComparer.Ordinal),
                Savings = new Dictionary<string, FileSaving>(data.Savings, StringComparer.Ordinal),
                LegacyBytesSaved = data.LegacyBytesSaved,
                LegacyImages = data.LegacyImages,
                SavingsTracked = data.SavingsTracked,
            };
        }
    }

    /// <summary>Writes changes to disk.</summary>
    public void Flush()
    {
        ActivityData copy;
        lock (_lock)
        {
            if (!_dirty || _data is null)
            {
                return;
            }

            _dirty = false;
            copy = new ActivityData
            {
                ImagesOptimised = _data.ImagesOptimised,
                BytesSaved = _data.BytesSaved,
                Recent = [.. _data.Recent],
                NeedsAttention = new Dictionary<string, AttentionEntry>(_data.NeedsAttention, StringComparer.Ordinal),
                Savings = new Dictionary<string, FileSaving>(_data.Savings, StringComparer.Ordinal),
                LegacyBytesSaved = _data.LegacyBytesSaved,
                LegacyImages = _data.LegacyImages,
                SavingsTracked = _data.SavingsTracked,
            };
        }

        JsonFile.Save(FilePath, copy);
    }

    private ActivityData Data
    {
        get
        {
            if (_data is null)
            {
                _data = JsonFile.Load<ActivityData>(FilePath) ?? new ActivityData();
                _data.NeedsAttention = new Dictionary<string, AttentionEntry>(_data.NeedsAttention ?? [], StringComparer.Ordinal);
                _data.Recent ??= [];
                _data.Savings = new Dictionary<string, FileSaving>(_data.Savings ?? [], StringComparer.Ordinal);
                if (!_data.SavingsTracked)
                {
                    // Totals from 0.3 and earlier can't be split per file: keep them as they are.
                    _data.LegacyBytesSaved = _data.BytesSaved;
                    _data.LegacyImages = _data.ImagesOptimised;
                    _data.SavingsTracked = true;
                }
            }

            return _data;
        }
    }
}
