using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using Jellyfin.Plugin.Jellysquash.Imaging;

namespace Jellyfin.Plugin.Jellysquash.Reporting;

/// <summary>
/// Remembers files found fine or replaced, so later runs skip them without opening them (design D7).
/// </summary>
public class CheckedFiles
{
    /// <summary>File name in the data folder.</summary>
    public const string FileName = "jellysquash-checked.json";

    private readonly Func<string> _folder;
    private readonly object _loadLock = new();
    private ConcurrentDictionary<string, Entry>? _entries;
    private volatile bool _dirty;

    /// <summary>
    /// Initializes a new instance of the <see cref="CheckedFiles"/> class.
    /// </summary>
    /// <param name="folder">Returns the plugin's data folder.</param>
    public CheckedFiles(Func<string> folder)
    {
        _folder = folder;
    }

    /// <summary>Gets the number of files remembered.</summary>
    public int Count => Entries.Count;

    private ConcurrentDictionary<string, Entry> Entries
    {
        get
        {
            if (_entries is null)
            {
                lock (_loadLock)
                {
                    _entries ??= new ConcurrentDictionary<string, Entry>(
                        JsonFile.Load<Dictionary<string, Entry>>(Path.Combine(_folder(), FileName)) ?? [],
                        StringComparer.Ordinal);
                }
            }

            return _entries;
        }
    }

    /// <summary>Whether a file is unchanged since it was last checked with the same settings.</summary>
    /// <param name="path">File path.</param>
    /// <param name="settingsHash">Hash of the row's settings.</param>
    /// <returns><c>true</c> to skip it.</returns>
    public bool IsUnchanged(string path, string settingsHash)
    {
        if (!Entries.TryGetValue(path, out var entry) || !string.Equals(entry.Hash, settingsHash, StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            var info = new FileInfo(path);
            return info.Exists && info.Length == entry.Length && info.LastWriteTimeUtc.Ticks == entry.Ticks;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Records a result. Fine and replaced files are remembered; anything else is forgotten.</summary>
    /// <param name="result">The result.</param>
    /// <param name="settingsHash">Hash of the row's settings.</param>
    public void Record(FileResult result, string settingsHash)
    {
        ArgumentNullException.ThrowIfNull(result);
        switch (result.Outcome)
        {
            case FileOutcome.Unchanged:
                return;
            case FileOutcome.Optimised or FileOutcome.WithinLimits or FileOutcome.NotSmaller or FileOutcome.Unsupported:
                if (result.NewPath is not null)
                {
                    Forget(result.Path);
                }

                Remember(result.CurrentPath, settingsHash);
                return;
            default:
                Forget(result.Path);
                return;
        }
    }

    /// <summary>Forgets every file, so the next run checks everything.</summary>
    public void Clear()
    {
        Entries.Clear();
        _dirty = true;
    }

    /// <summary>Writes changes to disk.</summary>
    public void Flush()
    {
        if (!_dirty)
        {
            return;
        }

        _dirty = false;
        JsonFile.Save(Path.Combine(_folder(), FileName), new Dictionary<string, Entry>(Entries, StringComparer.Ordinal));
    }

    private void Remember(string path, string hash)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Exists)
            {
                Entries[path] = new Entry(info.Length, info.LastWriteTimeUtc.Ticks, hash);
                _dirty = true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Forget(path);
        }
    }

    private void Forget(string path)
    {
        if (Entries.TryRemove(path, out _))
        {
            _dirty = true;
        }
    }

    /// <summary>One remembered file.</summary>
    /// <param name="Length">Size in bytes.</param>
    /// <param name="Ticks">Last-modified time, UTC ticks.</param>
    /// <param name="Hash">Settings hash.</param>
    public sealed record Entry(long Length, long Ticks, string Hash);
}
