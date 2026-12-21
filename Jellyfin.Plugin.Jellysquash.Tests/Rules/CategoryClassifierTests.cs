using Jellyfin.Plugin.Jellysquash.Rules;
using MediaBrowser.Model.Entities;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Rules;

public class CategoryClassifierTests
{
    [Theory]
    [InlineData(2000, 3000, ImageCategory.Poster)]
    [InlineData(1920, 1080, ImageCategory.Wide)]
    [InlineData(1400, 1400, ImageCategory.Square)]
    [InlineData(1000, 1200, ImageCategory.Square)] // exactly 1.2: square
    [InlineData(1000, 1201, ImageCategory.Poster)] // just over 1.2
    [InlineData(1000, 800, ImageCategory.Square)] // exactly 0.8: square
    [InlineData(1000, 799, ImageCategory.Wide)] // just under 0.8
    public void Primary_is_classified_by_shape(int w, int h, ImageCategory expected)
    {
        Assert.Equal(expected, CategoryClassifier.Classify(ImageType.Primary, false, w, h));
    }

    [Theory]
    [InlineData(2000, 3000)]
    [InlineData(1920, 1080)]
    [InlineData(500, 500)]
    public void Person_primary_is_person_whatever_its_shape(int w, int h)
    {
        Assert.Equal(ImageCategory.Person, CategoryClassifier.Classify(ImageType.Primary, true, w, h));
    }

    [Theory]
    [InlineData(ImageType.Thumb, ImageCategory.Wide)]
    [InlineData(ImageType.Disc, ImageCategory.Square)]
    [InlineData(ImageType.Logo, ImageCategory.Logo)]
    [InlineData(ImageType.Art, ImageCategory.Logo)]
    [InlineData(ImageType.Backdrop, ImageCategory.Backdrop)]
    [InlineData(ImageType.Banner, ImageCategory.Banner)]
    public void Fixed_types(ImageType type, ImageCategory expected)
    {
        // Shape is deliberately "wrong" to show it is ignored for these types.
        Assert.Equal(expected, CategoryClassifier.Classify(type, false, 1000, 3000));
    }

    [Theory]
    [InlineData(ImageType.Box)]
    [InlineData(ImageType.BoxRear)]
    [InlineData(ImageType.Menu)]
    [InlineData(ImageType.Screenshot)]
    public void Other_types_use_shape(ImageType type)
    {
        Assert.Equal(ImageCategory.Poster, CategoryClassifier.Classify(type, false, 2000, 3000));
        Assert.Equal(ImageCategory.Wide, CategoryClassifier.Classify(type, false, 1920, 1080));
    }

    [Theory]
    [InlineData(ImageType.Chapter)]
    [InlineData(ImageType.Profile)]
    public void Excluded_types(ImageType type)
    {
        Assert.Equal(ImageCategory.Excluded, CategoryClassifier.Classify(type, false, 2000, 3000));
    }
}
