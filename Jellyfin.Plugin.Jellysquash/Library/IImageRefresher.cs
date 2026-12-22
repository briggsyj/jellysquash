using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Jellysquash.Library;

/// <summary>Asks Jellyfin to download some image types of one item again.</summary>
public interface IImageRefresher
{
    /// <summary>Downloads the given image types again from the metadata providers. Text metadata is left alone.</summary>
    /// <param name="item">The item.</param>
    /// <param name="types">Image types to replace.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when Jellyfin has finished.</returns>
    Task RefreshImagesAsync(BaseItem item, IReadOnlyList<ImageType> types, CancellationToken cancellationToken);

    /// <summary>Downloads one image from a known address and saves it in place of the current one.</summary>
    /// <param name="item">The item.</param>
    /// <param name="type">The image type.</param>
    /// <param name="index">The image's index for types with several images (backdrops), otherwise <c>null</c>.</param>
    /// <param name="url">The address.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    Task SaveFromUrlAsync(BaseItem item, ImageType type, int? index, string url, CancellationToken cancellationToken);
}
