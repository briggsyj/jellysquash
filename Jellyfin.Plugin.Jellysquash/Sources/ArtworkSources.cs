using System;
using System.Collections.Generic;
using System.IO;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Reporting;

namespace Jellyfin.Plugin.Jellysquash.Sources;

/// <summary>Where an image file was downloaded from, and the file it describes.</summary>
/// <param name="Url">The web address Jellyfin downloaded the original from.</param>
/// <param name="Length">The file's length when recorded.</param>
/// <param name="Ticks">The file's last-write time when recorded.</param>
/// <param name="RecordedUtc">When it was recorded.</param>
public sealed record SourceEntry(string Url, long Length, long Ticks, DateTime RecordedUtc);

/// <summary>
/// The web address each image was first downloaded from, by file path, saved as
/// jellysquash-sources.json in the plugin's data folder. "Download again" uses it to
/// fetch the same image. An address only counts while the file is still the one it
/// was recorded for: a file replaced by something else (an upload, another download)
/// loses it.
/// </summary>
public class ArtworkSources
{
    /// <summary>The file name.</summary>
    public const string FileName = "jellysquash-sources.json";

    private readonly Func<string> _folder;
    private readonly object _lock = new();
    private Dictionary<string, SourceEntry>? _entries;
    private bool _dirty;

    /// <summary>Initializes a new instance of the <see cref="ArtworkSources"/> class.</summary>
    /// <param name="folder">The data folder.</param>
    public ArtworkSources(Func<string> folder)
    {
        _folder = folder;
    }

    private string FilePath => Path.Combine(_folder(), FileName);

    private Dictionary<string, SourceEntry> Entries
        => _entries ??= new Dictionary<string, SourceEntry>(JsonFile.Load<Dictionary<string, SourceEntry>>(FilePath) ?? [], StringComparer.Ordinal);

    /// <summary>Records a result: a new address, or the same address for the file after optimising.</summary>
    /// <param name="result">The result.</param>
    public void Record(FileResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        lock (_lock)
        {
            var entries = Entries;
            entries.TryGetValue(result.Path, out var existing);
            var url = result.SourceUrl
                ?? (existing is not null && existing.Length == result.OriginalBytes && result.OriginalBytes > 0 ? existing.Url : null);
            if (url is null)
            {
                return;
            }

            var current = result.CurrentPath;
            var info = new FileInfo(current);
            if (!info.Exists)
            {
                return;
            }

            if (!string.Equals(current, result.Path, StringComparison.Ordinal))
            {
                entries.Remove(result.Path);
            }

            var entry = new SourceEntry(url, info.Length, info.LastWriteTimeUtc.Ticks, existing?.Url == url ? existing.RecordedUtc : DateTime.UtcNow);
            if (!entries.TryGetValue(current, out var old) || old != entry)
            {
                entries[current] = entry;
                _dirty = true;
            }
        }
    }

    /// <summary>Gets the address for a file, if the file is still the one recorded.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The address, or <c>null</c>.</returns>
    public string? UrlFor(string path)
    {
        SourceEntry? entry;
        lock (_lock)
        {
            Entries.TryGetValue(path, out entry);
        }

        if (entry is null)
        {
            return null;
        }

        var info = new FileInfo(path);
        return info.Exists && info.Length == entry.Length && info.LastWriteTimeUtc.Ticks == entry.Ticks ? entry.Url : null;
    }

    /// <summary>Forgets a file.</summary>
    /// <param name="path">The file.</param>
    public void Forget(string path)
    {
        lock (_lock)
        {
            _dirty |= Entries.Remove(path);
        }
    }

    /// <summary>Saves changes.</summary>
    public void Flush()
    {
        Dictionary<string, SourceEntry> copy;
        lock (_lock)
        {
            if (!_dirty || _entries is null)
            {
                return;
            }

            _dirty = false;
            copy = new Dictionary<string, SourceEntry>(_entries, StringComparer.Ordinal);
        }

        JsonFile.Save(FilePath, copy);
    }
}
