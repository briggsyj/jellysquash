namespace Jellyfin.Plugin.Jellysquash.Rules;

/// <summary>What to do with an image.</summary>
public enum SizeAction
{
    /// <summary>Leave the image alone.</summary>
    Skip = 0,

    /// <summary>Resize to the target size.</summary>
    Resize,

    /// <summary>Keep the size, re-compress, and keep it only if the saving is large enough.</summary>
    Recompress,
}

/// <summary>
/// The planned change for one image.
/// </summary>
/// <param name="Action">The action.</param>
/// <param name="Width">Target width.</param>
/// <param name="Height">Target height.</param>
public readonly record struct SizePlan(SizeAction Action, int Width, int Height);
