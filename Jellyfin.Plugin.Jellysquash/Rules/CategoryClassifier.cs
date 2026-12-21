using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Jellysquash.Rules;

/// <summary>
/// Decides which rule category an image belongs to (design D5).
/// </summary>
public static class CategoryClassifier
{
    /// <summary>Aspect ratio (height / width) above which an image is portrait.</summary>
    public const double PortraitAbove = 1.2;

    /// <summary>Aspect ratio (height / width) below which an image is wide.</summary>
    public const double WideBelow = 0.8;

    /// <summary>
    /// Classifies an image.
    /// </summary>
    /// <param name="type">Jellyfin image type.</param>
    /// <param name="isPerson">Whether the image belongs to a person item.</param>
    /// <param name="width">Actual width in pixels.</param>
    /// <param name="height">Actual height in pixels.</param>
    /// <returns>The category.</returns>
    public static ImageCategory Classify(ImageType type, bool isPerson, int width, int height)
    {
        switch (type)
        {
            case ImageType.Primary when isPerson:
                return ImageCategory.Person;
            case ImageType.Primary:
            case ImageType.Box:
            case ImageType.BoxRear:
            case ImageType.Menu:
            case ImageType.Screenshot:
                return ByShape(width, height);
            case ImageType.Thumb:
                return ImageCategory.Wide;
            case ImageType.Disc:
                return ImageCategory.Square;
            case ImageType.Logo:
            case ImageType.Art:
                return ImageCategory.Logo;
            case ImageType.Backdrop:
                return ImageCategory.Backdrop;
            case ImageType.Banner:
                return ImageCategory.Banner;
            default:
                return ImageCategory.Excluded;
        }
    }

    /// <summary>
    /// Classifies by aspect ratio: portrait (h/w &gt; 1.2), square (0.8-1.2) or wide (&lt; 0.8).
    /// </summary>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <returns>Poster, Square or Wide.</returns>
    public static ImageCategory ByShape(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return ImageCategory.Excluded;
        }

        var aspect = (double)height / width;
        if (aspect > PortraitAbove)
        {
            return ImageCategory.Poster;
        }

        return aspect < WideBelow ? ImageCategory.Wide : ImageCategory.Square;
    }
}
