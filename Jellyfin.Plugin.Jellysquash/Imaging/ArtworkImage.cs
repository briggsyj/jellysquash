using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Jellysquash.Imaging;

/// <summary>
/// One local artwork file to examine.
/// </summary>
/// <param name="Path">Absolute file path.</param>
/// <param name="Type">Jellyfin image type.</param>
/// <param name="IsPerson">Whether it belongs to a person item.</param>
public sealed record ArtworkImage(string Path, ImageType Type, bool IsPerson);
