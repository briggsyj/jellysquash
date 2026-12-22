using System;

namespace Jellyfin.Plugin.Jellysquash.Rules;

/// <summary>
/// Size maths: boxes from ratios, fitting and shrink steps (design D2, D4).
/// </summary>
public static class SizePlanner
{
    /// <summary>Most extra resizes after the first save.</summary>
    public const int MaxShrinkAttempts = 3;

    /// <summary>
    /// Works out a row's box. An empty side follows the row's ratio, or has no limit.
    /// </summary>
    /// <param name="info">The row.</param>
    /// <param name="maxWidth">Set width, or 0 when empty.</param>
    /// <param name="maxHeight">Set height, or 0 when empty.</param>
    /// <returns>Width and height; 0 means no limit.</returns>
    public static (int Width, int Height) Box(KindInfo info, int maxWidth, int maxHeight)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (!info.HasRatio)
        {
            return (maxWidth, maxHeight);
        }

        if (maxWidth > 0 && maxHeight <= 0)
        {
            return (maxWidth, Round((double)maxWidth * info.RatioHeight / info.RatioWidth));
        }

        if (maxHeight > 0 && maxWidth <= 0)
        {
            return (Round((double)maxHeight * info.RatioWidth / info.RatioHeight), maxHeight);
        }

        return (maxWidth, maxHeight);
    }

    /// <summary>
    /// Fits an image inside a box, keeping its shape. Never enlarges.
    /// </summary>
    /// <param name="boxWidth">Box width, 0 for no limit.</param>
    /// <param name="boxHeight">Box height, 0 for no limit.</param>
    /// <param name="width">Image width.</param>
    /// <param name="height">Image height.</param>
    /// <returns>The fitted size, equal to the image size when it already fits.</returns>
    public static (int Width, int Height) Fit(int boxWidth, int boxHeight, int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return (width, height);
        }

        var scale = 1d;
        if (boxWidth > 0)
        {
            scale = Math.Min(scale, (double)boxWidth / width);
        }

        if (boxHeight > 0)
        {
            scale = Math.Min(scale, (double)boxHeight / height);
        }

        if (scale >= 1d)
        {
            return (width, height);
        }

        var w = Math.Max(1, Round(width * scale));
        var h = Math.Max(1, Round(height * scale));

        // Rounding must never push a side past its limit.
        if (boxWidth > 0)
        {
            w = Math.Min(w, boxWidth);
        }

        if (boxHeight > 0)
        {
            h = Math.Min(h, boxHeight);
        }

        return (w, h);
    }

    /// <summary>The smallest size a shrink may reach: <paramref name="minScalePercent"/> of the fitted size.</summary>
    /// <param name="fitWidth">Fitted width.</param>
    /// <param name="fitHeight">Fitted height.</param>
    /// <param name="minScalePercent">Never shrink below (%).</param>
    /// <returns>The floor size.</returns>
    public static (int Width, int Height) Floor(int fitWidth, int fitHeight, int minScalePercent)
        => (Math.Max(1, Round(fitWidth * minScalePercent / 100d)), Math.Max(1, Round(fitHeight * minScalePercent / 100d)));

    /// <summary>
    /// The next, smaller size to try when a file is over its target. Takes big steps: the
    /// pixel count is scaled by target / size with a 5% margin. The last attempt goes to the floor.
    /// </summary>
    /// <param name="width">Current width.</param>
    /// <param name="height">Current height.</param>
    /// <param name="bytes">Current file size.</param>
    /// <param name="targetBytes">Target file size.</param>
    /// <param name="floor">Smallest allowed size.</param>
    /// <param name="attempt">Attempt number, 1 to <see cref="MaxShrinkAttempts"/>.</param>
    /// <returns>The next size, or <c>null</c> when no smaller size is allowed.</returns>
    public static (int Width, int Height)? NextShrink(int width, int height, long bytes, long targetBytes, (int Width, int Height) floor, int attempt)
    {
        if (bytes <= targetBytes || width <= floor.Width || height <= floor.Height || attempt > MaxShrinkAttempts)
        {
            return null;
        }

        var scale = attempt == MaxShrinkAttempts ? 0d : Math.Sqrt((double)targetBytes / bytes) * 0.95;
        var w = Math.Max(floor.Width, Round(width * scale));
        var h = Math.Max(floor.Height, Round(height * scale));
        if (w >= width && h >= height)
        {
            return null;
        }

        return (Math.Min(w, width), Math.Min(h, height));
    }

    /// <summary>
    /// Whether a new file should replace the original (design D5).
    /// </summary>
    /// <param name="resizedOrConverted">The image was resized or its format changed.</param>
    /// <param name="minSavingPercent">Replace only if smaller by (%), for re-encodes at the same size and format.</param>
    /// <param name="originalBytes">Original size.</param>
    /// <param name="newBytes">New size.</param>
    /// <returns><c>true</c> to replace.</returns>
    public static bool ShouldReplace(bool resizedOrConverted, int minSavingPercent, long originalBytes, long newBytes)
    {
        if (newBytes <= 0)
        {
            return false;
        }

        if (resizedOrConverted)
        {
            return newBytes <= originalBytes;
        }

        return newBytes <= originalBytes * (100d - minSavingPercent) / 100d;
    }

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
