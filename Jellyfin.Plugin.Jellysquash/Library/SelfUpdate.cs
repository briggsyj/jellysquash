using System;
using System.Threading;

namespace Jellyfin.Plugin.Jellysquash.Library;

/// <summary>
/// Marks item updates that Jellysquash makes itself, so the automatic optimiser does
/// not queue the item again because of its own write.
/// </summary>
public static class SelfUpdate
{
    private static readonly AsyncLocal<int> Depth = new();

    /// <summary>Gets a value indicating whether the current flow is inside a Jellysquash update.</summary>
    public static bool Active => Depth.Value > 0;

    /// <summary>Starts a Jellysquash update; dispose to end it.</summary>
    /// <returns>The scope.</returns>
    public static IDisposable Begin()
    {
        Depth.Value++;
        return new Scope();
    }

    private sealed class Scope : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (!_done)
            {
                _done = true;
                Depth.Value--;
            }
        }
    }
}
