using System;
using System.Collections.Generic;
using System.Globalization;
using Jellyfin.Plugin.Jellysquash.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.Jellysquash;

/// <summary>
/// The Jellysquash plugin: shrinks oversized artwork so image-heavy pages load fast.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>The plugin's stable identifier (also used in build.yaml and the manifest).</summary>
    public const string PluginGuid = "ff586bfe-f7f9-4a48-abf1-047d16fa0f11";

    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Jellyfin application paths.</param>
    /// <param name="xmlSerializer">Jellyfin XML serializer.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
        try
        {
            if (Configuration.Migrate())
            {
                SaveConfiguration();
            }
        }
        catch (Exception)
        {
            // A settings file that can't be migrated keeps working with its old values.
        }
    }

    /// <summary>Gets the running plugin instance.</summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => "Jellysquash";

    /// <inheritdoc />
    public override string Description => "Makes artwork smaller so pages load faster.";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse(PluginGuid, CultureInfo.InvariantCulture);

    /// <summary>Gets the settings page name, which includes the plugin version, e.g. <c>Jellysquash.0.2.1.0</c>.</summary>
    public string PageName => $"{Name}.{Version}";

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return
        [
            new PluginPageInfo
            {
                // The version is part of the page's address, so a browser or proxy cache can
                // never serve the previous version's settings page after an update.
                Name = PageName,
                DisplayName = Name,
                EmbeddedResourcePath = $"{GetType().Namespace}.Configuration.configPage.html",
            },
        ];
    }
}
