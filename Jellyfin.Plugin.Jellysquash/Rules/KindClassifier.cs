using Jellyfin.Data.Enums;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Jellysquash.Rules;

/// <summary>
/// Picks the settings row for an image (design D1).
/// </summary>
public static class KindClassifier
{
    /// <summary>
    /// Picks the row for an image of <paramref name="type"/> on an item of <paramref name="itemKind"/>.
    /// </summary>
    /// <param name="type">Jellyfin image type.</param>
    /// <param name="itemKind">Kind of the item the image belongs to.</param>
    /// <returns>The row, or <c>null</c> when the image is never optimised (Profile).</returns>
    public static ArtworkKind? Classify(ImageType type, BaseItemKind itemKind) => type switch
    {
        ImageType.Primary => itemKind switch
        {
            BaseItemKind.Person => ArtworkKind.PrimaryPerson,
            BaseItemKind.Episode => ArtworkKind.PrimaryEpisode,
            BaseItemKind.Audio or BaseItemKind.MusicAlbum or BaseItemKind.MusicArtist or BaseItemKind.MusicVideo => ArtworkKind.PrimaryMusic,
            _ => ArtworkKind.PrimaryVideo,
        },
        ImageType.Art => ArtworkKind.Art,
        ImageType.Backdrop => ArtworkKind.Backdrop,
        ImageType.Banner => ArtworkKind.Banner,
        ImageType.Logo => ArtworkKind.Logo,
        ImageType.Thumb => ArtworkKind.Thumb,
        ImageType.Disc => ArtworkKind.Disc,
        ImageType.Box => ArtworkKind.Box,
        ImageType.BoxRear => ArtworkKind.BoxRear,
        ImageType.Screenshot => ArtworkKind.Screenshot,
        ImageType.Menu => ArtworkKind.Menu,
        ImageType.Chapter => ArtworkKind.Chapter,
        _ => null,
    };
}
