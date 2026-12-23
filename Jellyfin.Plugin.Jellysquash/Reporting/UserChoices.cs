using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Jellyfin.Plugin.Jellysquash.Reporting;

/// <summary>
/// A decision the administrator made about one file under Needs attention. It holds while the
/// file's size and date stay as they were: a new picture at the same path is treated as new.
/// </summary>
/// <param name="Length">File size when decided.</param>
/// <param name="Ticks">Last-modified time when decided, UTC ticks.</param>
/// <param name="Ignored">The entry that was ignored, or <c>null</c> for a picture recompressed by hand.</param>
public sealed record UserChoice(long Length, long Ticks, AttentionEntry? Ignored);

/// <summary>
/// Remembers ignored pictures and pictures recompressed by hand (spec artwork-attention).
/// </summary>
public class UserChoices
{
    /// <summary>File name in the data folder.</summary>
    public const string FileName = "jellysquash-choices.json";

    private readonly Func<string> _folder;
    private readonly object _lock = new();
    private Dictionary<string, UserChoice>? _choices;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserChoices"/> class.
    /// </summary>
    /// <param name="folder">Returns the plugin's data folder.</param>
    public UserChoices(Func<string> folder)
    {
        _folder = folder;
    }

    private string FilePath => Path.Combine(_folder(), FileName);

    private Dictionary<string, UserChoice> Choices
        => _choices ??= new Dictionary<string, UserChoice>(JsonFile.Load<Dictionary<string, UserChoice>>(FilePath) ?? [], StringComparer.Ordinal);

    /// <summary>Whether the file is ignored: Jellysquash must leave it alone.</summary>
    /// <param name="path">File path.</param>
    /// <returns><c>true</c> when ignored and unchanged since.</returns>
    public bool IsIgnored(string path)
    {
        lock (_lock)
        {
            return Current(path) is { Ignored: not null };
        }
    }

    /// <summary>Whether the file was ignored or recompressed by hand, so it must not be downloaded again.</summary>
    /// <param name="path">File path.</param>
    /// <returns><c>true</c> when decided and unchanged since.</returns>
    public bool IsDecided(string path)
    {
        lock (_lock)
        {
            return Current(path) is not null;
        }
    }

    /// <summary>The ignored pictures whose file is still as it was, newest first.</summary>
    /// <returns>The entries.</returns>
    public IReadOnlyList<AttentionEntry> Ignored()
    {
        lock (_lock)
        {
            return Choices.Keys.ToList()
                .Select(p => Current(p)?.Ignored)
                .OfType<AttentionEntry>()
                .OrderByDescending(e => e.TimeUtc)
                .ToList();
        }
    }

    /// <summary>Ignores a picture.</summary>
    /// <param name="entry">Its Needs attention entry.</param>
    public void Ignore(AttentionEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Set(entry.Path, entry);
    }

    /// <summary>Records that a picture was recompressed by hand.</summary>
    /// <param name="path">The new file.</param>
    public void Recompressed(string path) => Set(path, null);

    /// <summary>Stops ignoring a picture.</summary>
    /// <param name="path">File path.</param>
    /// <returns>Its entry, or <c>null</c> when it was not ignored.</returns>
    public AttentionEntry? Restore(string path)
    {
        lock (_lock)
        {
            if (Current(path)?.Ignored is not { } entry)
            {
                return null;
            }

            Choices.Remove(path);
            Save();
            return entry;
        }
    }

    private void Set(string path, AttentionEntry? ignored)
    {
        var info = new FileInfo(path);
        lock (_lock)
        {
            Choices[path] = new UserChoice(info.Length, info.LastWriteTimeUtc.Ticks, ignored);
            Save();
        }
    }

    // The choice for a path, while the file is unchanged. Called under the lock.
    private UserChoice? Current(string path)
    {
        if (!Choices.TryGetValue(path, out var choice))
        {
            return null;
        }

        try
        {
            var info = new FileInfo(path);

            return info.Exists && info.Length == choice.Length && info.LastWriteTimeUtc.Ticks == choice.Ticks ? choice : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Choices are rare and made by hand: written at once.
    private void Save() => JsonFile.Save(FilePath, Choices);
}
