using System;
using System.IO;
using Jellyfin.Plugin.Jellysquash.Imaging;
using MediaBrowser.Controller.Entities;
using SkiaSharp;

namespace Jellyfin.Plugin.Jellysquash.Library;

/// <summary>
/// Corrects Jellyfin's record of images that versions before 0.3.2 optimised: they kept
/// the original date, so Jellyfin still lists the original size and serves the old tag.
/// An image whose file is now smaller than its record gets a new date and its real size.
/// </summary>
public static class ImageRecordFixer
{
    /// <summary>Corrects the item's image records in place.</summary>
    /// <param name="item">The item.</param>
    /// <param name="now">The new date for corrected files.</param>
    /// <returns>The number of records corrected; the caller saves the item when above 0.</returns>
    public static int Fix(BaseItem item, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(item);
        var fixedCount = 0;
        foreach (var info in item.ImageInfos ?? [])
        {
            if (info.Width <= 0 || info.Height <= 0 || string.IsNullOrEmpty(info.Path)
                || PathRules.IsRemote(info.Path) || !File.Exists(info.Path))
            {
                continue;
            }

            if (RealSize(info.Path) is not { } real
                || (real.Width == info.Width && real.Height == info.Height)
                || (long)real.Width * real.Height >= (long)info.Width * info.Height)
            {
                continue;
            }

            try
            {
                File.SetLastWriteTimeUtc(info.Path, now);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            info.DateModified = File.GetLastWriteTimeUtc(info.Path);
            info.Width = real.Width;
            info.Height = real.Height;
            fixedCount++;
        }

        return fixedCount;
    }

    private static (int Width, int Height)? RealSize(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var codec = SKCodec.Create(stream);
            return codec is null ? null : ArtworkOptimiser.OrientedSizeOf(codec);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
