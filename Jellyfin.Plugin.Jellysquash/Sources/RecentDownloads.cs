using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Security.Cryptography;

namespace Jellyfin.Plugin.Jellysquash.Sources;

/// <summary>
/// The web addresses of images Jellyfin downloaded recently, by a hash of their bytes.
/// Jellyfin saves a downloaded image as it came, so the saved file's hash finds its address.
/// Kept in memory only: an image is normally optimised seconds after it is saved.
/// </summary>
public class RecentDownloads
{
    /// <summary>The most addresses kept.</summary>
    public const int Capacity = 10_000;

    /// <summary>How long an address is kept.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);

    private readonly ConcurrentDictionary<string, (string Url, DateTime SeenUtc)> _byHash = new(StringComparer.Ordinal);
    private readonly Func<DateTime> _now;

    /// <summary>Initializes a new instance of the <see cref="RecentDownloads"/> class.</summary>
    public RecentDownloads()
        : this(() => DateTime.UtcNow)
    {
    }

    internal RecentDownloads(Func<DateTime> now)
    {
        _now = now;
    }

    /// <summary>Gets the number of addresses kept.</summary>
    public int Count => _byHash.Count;

    /// <summary>Hashes image bytes.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The lower-case hex SHA-256.</returns>
    public static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Notes a download.</summary>
    /// <param name="url">Its address.</param>
    /// <param name="bytes">Its bytes.</param>
    public void Add(string url, ReadOnlySpan<byte> bytes)
    {
        _byHash[Hash(bytes)] = (url, _now());
        if (_byHash.Count > Capacity)
        {
            Prune();
        }
    }

    /// <summary>Finds the address of an image with these bytes.</summary>
    /// <param name="bytes">The saved file's bytes.</param>
    /// <returns>The address, or <c>null</c>.</returns>
    public string? Find(ReadOnlySpan<byte> bytes)
        => !_byHash.IsEmpty && _byHash.TryGetValue(Hash(bytes), out var hit) && _now() - hit.SeenUtc <= MaxAge ? hit.Url : null;

    private void Prune()
    {
        var cutoff = _now() - MaxAge;
        foreach (var old in _byHash.Where(e => e.Value.SeenUtc < cutoff).Select(e => e.Key).ToList())
        {
            _byHash.TryRemove(old, out _);
        }

        // Still full: drop the oldest tenth.
        if (_byHash.Count > Capacity)
        {
            foreach (var old in _byHash.OrderBy(e => e.Value.SeenUtc).Take(Capacity / 10).Select(e => e.Key).ToList())
            {
                _byHash.TryRemove(old, out _);
            }
        }
    }
}
