namespace Jellyfin.Plugin.Jellysquash.Rules;

/// <summary>
/// The rule category an image falls into.
/// </summary>
public enum ImageCategory
{
    /// <summary>Never optimised (chapter images, user profile pictures).</summary>
    Excluded = 0,

    /// <summary>Portrait images such as movie and series posters.</summary>
    Poster,

    /// <summary>Wide images such as episode stills and thumbs.</summary>
    Wide,

    /// <summary>Photos of people.</summary>
    Person,

    /// <summary>Square images such as album and disc art.</summary>
    Square,

    /// <summary>Logos and clear art, usually transparent PNGs.</summary>
    Logo,

    /// <summary>Full-screen backdrops (fanart).</summary>
    Backdrop,

    /// <summary>Banners.</summary>
    Banner,
}
