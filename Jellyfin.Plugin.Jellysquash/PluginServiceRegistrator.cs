using System;
using System.IO;
using Jellyfin.Plugin.Jellysquash.Attention;
using Jellyfin.Plugin.Jellysquash.AutoOptimise;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Library;
using Jellyfin.Plugin.Jellysquash.Reporting;
using Jellyfin.Plugin.Jellysquash.Sources;
using Jellyfin.Plugin.Jellysquash.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace Jellyfin.Plugin.Jellysquash;

/// <summary>
/// Registers the plugin's services with Jellyfin's dependency injection container.
/// Scheduled tasks and the API controller are discovered by Jellyfin itself.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<Func<PluginConfiguration>>(() => Plugin.Instance?.Configuration ?? new PluginConfiguration());
        serviceCollection.AddSingleton<IArtworkRecordUpdater, LibraryRecordUpdater>();
        serviceCollection.AddSingleton<ArtworkOptimiser>();
        serviceCollection.AddSingleton<ArtworkEnumerator>();
        serviceCollection.AddSingleton<ArtworkRunner>();
        serviceCollection.AddSingleton<IImageRefresher, ProviderImageRefresher>();
        serviceCollection.AddSingleton(sp => new RedownloadScope(() => sp.GetRequiredService<IServerApplicationPaths>().InternalMetadataPath));
        serviceCollection.AddSingleton(sp => new ScanReportStore(DataFolder(sp)));
        serviceCollection.AddSingleton(sp => new CheckedFiles(DataFolder(sp)));
        serviceCollection.AddSingleton(sp => new ActivityStore(DataFolder(sp)));
        serviceCollection.AddSingleton(sp => new ArtworkSources(DataFolder(sp)));
        serviceCollection.AddSingleton(sp => new ShrunkFiles(DataFolder(sp), sp.GetRequiredService<ArtworkSources>()));
        serviceCollection.AddSingleton(sp => new RedownloadReportStore(DataFolder(sp)));
        serviceCollection.AddSingleton(sp => new UserChoices(DataFolder(sp)));
        serviceCollection.AddSingleton<IArtworkLocator, ArtworkLocator>();
        serviceCollection.AddSingleton<AttentionService>();
        serviceCollection.AddSingleton<RecentDownloads>();
        serviceCollection.AddSingleton<IHttpMessageHandlerBuilderFilter, DownloadWatcherFilter>();
        serviceCollection.AddHostedService<AutoOptimiseService>();
        serviceCollection.AddHostedService<StartupScan>();
    }

    private static Func<string> DataFolder(IServiceProvider sp)
    {
        var paths = sp.GetRequiredService<IApplicationPaths>();
        return () => Plugin.Instance?.DataFolderPath ?? Path.Combine(paths.PluginsPath, "Jellysquash");
    }
}
