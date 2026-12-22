namespace Jellyfin.Plugin.Jellysquash.Imaging;

/// <summary>
/// Updates Jellyfin's record of an image after the file was replaced: its path when the
/// format changed, its date and its dimensions. The new date gives the image a new tag,
/// so clients and caches fetch the smaller file.
/// </summary>
public interface IArtworkRecordUpdater
{
    /// <summary>
    /// Updates the item (or chapter) record for <paramref name="image"/>.
    /// Throws when the record cannot be updated.
    /// </summary>
    /// <param name="image">The image, with its old path.</param>
    /// <param name="newPath">The new file when the format changed, otherwise <c>null</c>.</param>
    /// <param name="width">The new width.</param>
    /// <param name="height">The new height.</param>
    void Update(ArtworkImage image, string? newPath, int width, int height);
}
