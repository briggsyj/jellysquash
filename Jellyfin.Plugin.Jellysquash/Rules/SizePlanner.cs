using System;

namespace Jellyfin.Plugin.Jellysquash.Rules;

/// <summary>
/// Works out the target size for an image (design D6).
/// </summary>
public static class SizePlanner
{
    /// <summary>
    /// Plans the change for an image of the given size under a rule. Never upscales.
    /// </summary>
    /// <param name="rule">The category's rule.</param>
    /// <param name="width">Actual width.</param>
    /// <param name="height">Actual height.</param>
    /// <returns>The plan.</returns>
    public static SizePlan Plan(SizingRule rule, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (width <= 0 || height <= 0)
        {
            return new SizePlan(SizeAction.Skip, width, height);
        }

        var scale = Math.Min(1d, (double)rule.MaxWidth / width);
        if (rule.MaxHeight > 0)
        {
            scale = Math.Min(scale, (double)rule.MaxHeight / height);
        }

        if (scale >= 1d)
        {
            return new SizePlan(rule.RecompressWithinLimits ? SizeAction.Recompress : SizeAction.Skip, width, height);
        }

        var targetWidth = Math.Max(1, (int)Math.Round(width * scale, MidpointRounding.AwayFromZero));
        var targetHeight = Math.Max(1, (int)Math.Round(height * scale, MidpointRounding.AwayFromZero));

        // Rounding must never push a side past its limit.
        targetWidth = Math.Min(targetWidth, rule.MaxWidth);
        if (rule.MaxHeight > 0)
        {
            targetHeight = Math.Min(targetHeight, rule.MaxHeight);
        }

        if (targetWidth >= width && targetHeight >= height)
        {
            return new SizePlan(rule.RecompressWithinLimits ? SizeAction.Recompress : SizeAction.Skip, width, height);
        }

        return new SizePlan(SizeAction.Resize, targetWidth, targetHeight);
    }

    /// <summary>
    /// Whether a re-encoded file should replace the original.
    /// </summary>
    /// <param name="plan">The plan that produced the new file.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="originalBytes">Original size in bytes.</param>
    /// <param name="newBytes">New size in bytes.</param>
    /// <returns><c>true</c> to replace.</returns>
    public static bool ShouldReplace(SizePlan plan, SizingRule rule, long originalBytes, long newBytes)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (plan.Action == SizeAction.Skip || newBytes <= 0 || newBytes >= originalBytes)
        {
            return false;
        }

        if (plan.Action == SizeAction.Recompress)
        {
            var savingPercent = 100d * (originalBytes - newBytes) / originalBytes;
            return savingPercent > rule.MinSavingPercent;
        }

        return true;
    }
}
