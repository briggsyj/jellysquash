using System;
using System.IO;
using Jellyfin.Plugin.Jellysquash.AutoOptimise;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Library;
using Jellyfin.Plugin.Jellysquash.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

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
        serviceCollection.AddSingleton<ArtworkOptimiser>();
        serviceCollection.AddSingleton<ArtworkEnumerator>();
        serviceCollection.AddSingleton<ArtworkRunner>();
        serviceCollection.AddSingleton(sp => new ScanReportStore(() =>
            Plugin.Instance?.DataFolderPath
            ?? Path.Combine(sp.GetRequiredService<IApplicationPaths>().PluginsPath, "Jellysquash")));
        serviceCollection.AddHostedService<AutoOptimiseService>();
    }
}
