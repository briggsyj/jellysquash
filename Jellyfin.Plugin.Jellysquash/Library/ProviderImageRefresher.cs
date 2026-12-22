using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;

namespace Jellyfin.Plugin.Jellysquash.Library;

/// <summary>Downloads images again through Jellyfin's provider manager.</summary>
public class ProviderImageRefresher : IImageRefresher
{
    private readonly IProviderManager _providerManager;
    private readonly IFileSystem _fileSystem;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProviderImageRefresher"/> class.
    /// </summary>
    /// <param name="providerManager">Provider manager.</param>
    /// <param name="fileSystem">File system.</param>
    public ProviderImageRefresher(IProviderManager providerManager, IFileSystem fileSystem)
    {
        _providerManager = providerManager;
        _fileSystem = fileSystem;
    }

    /// <inheritdoc />
    public Task RefreshImagesAsync(BaseItem item, IReadOnlyList<ImageType> types, CancellationToken cancellationToken)
    {
        var options = new MetadataRefreshOptions(new DirectoryService(_fileSystem))
        {
            MetadataRefreshMode = MetadataRefreshMode.None,
            ImageRefreshMode = MetadataRefreshMode.FullRefresh,
            ReplaceAllImages = false,
            ReplaceImages = [.. types],
            IsAutomated = false,
        };
        return _providerManager.RefreshSingleItem(item, options, cancellationToken);
    }

    /// <inheritdoc />
    public async Task SaveFromUrlAsync(BaseItem item, ImageType type, int? index, string url, CancellationToken cancellationToken)
    {
        await _providerManager.SaveImage(item, url, type, index, cancellationToken).ConfigureAwait(false);
        await item.UpdateToRepositoryAsync(ItemUpdateType.ImageUpdate, cancellationToken).ConfigureAwait(false);
    }
}
