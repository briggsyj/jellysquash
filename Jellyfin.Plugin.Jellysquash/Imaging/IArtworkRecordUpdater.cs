namespace Jellyfin.Plugin.Jellysquash.Imaging;

/// <summary>
/// Points Jellyfin's record of an image at a new file after a format change (design D6).
/// </summary>
public interface IArtworkRecordUpdater
{
    /// <summary>
    /// Updates the item (or chapter) so the image's path is <paramref name="newPath"/>.
    /// Throws when the record cannot be updated; the caller then keeps the old file.
    /// </summary>
    /// <param name="image">The image, with its old path.</param>
    /// <param name="newPath">The new file, already written.</param>
    void UpdatePath(ArtworkImage image, string newPath);
}
