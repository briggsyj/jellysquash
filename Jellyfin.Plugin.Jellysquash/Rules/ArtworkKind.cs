namespace Jellyfin.Plugin.Jellysquash.Rules;

/// <summary>
/// One settings row: a Jellyfin image type, with Primary split by the item it belongs to (design D1).
/// </summary>
public enum ArtworkKind
{
    /// <summary>Primary image of a movie, series, season or anything else not listed below.</summary>
    PrimaryVideo = 0,

    /// <summary>Primary image of an episode (a still).</summary>
    PrimaryEpisode,

    /// <summary>Primary image of a person.</summary>
    PrimaryPerson,

    /// <summary>Primary image of music: albums, artists, songs and music videos.</summary>
    PrimaryMusic,

    /// <summary>Clear art.</summary>
    Art,

    /// <summary>Backdrop (fanart).</summary>
    Backdrop,

    /// <summary>Banner.</summary>
    Banner,

    /// <summary>Logo.</summary>
    Logo,

    /// <summary>Thumb.</summary>
    Thumb,

    /// <summary>Disc art.</summary>
    Disc,

    /// <summary>Box art, front.</summary>
    Box,

    /// <summary>Box art, back.</summary>
    BoxRear,

    /// <summary>Screenshot.</summary>
    Screenshot,

    /// <summary>Menu image.</summary>
    Menu,

    /// <summary>Chapter image.</summary>
    Chapter,
}

/// <summary>The format a row saves images in.</summary>
public enum OutputFormat
{
    /// <summary>JPEG (lossy, no transparency).</summary>
    Jpeg = 0,

    /// <summary>WebP (lossy, or lossless for transparent artwork).</summary>
    Webp,

    /// <summary>PNG (lossless).</summary>
    Png,
}
