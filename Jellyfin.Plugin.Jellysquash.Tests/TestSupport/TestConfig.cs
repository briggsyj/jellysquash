using System.Linq;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Rules;

namespace Jellyfin.Plugin.Jellysquash.Tests.TestSupport;

/// <summary>Settings for tests.</summary>
public static class TestConfig
{
    /// <summary>Settings with every row set to a preset (the image tests were written for 1440p).</summary>
    /// <param name="name">Preset name.</param>
    /// <returns>The settings.</returns>
    public static PluginConfiguration WithPreset(string name = "1440p")
    {
        var preset = Presets.ByName(name)!;
        var config = new PluginConfiguration();
        config.Rules = config.Rules.Select(r => new ArtworkRule
        {
            Kind = r.Kind,
            Format = r.Format,
            MaxWidth = preset.For(r.Kind).MaxWidth,
            Quality = preset.Quality,
            ShrinkOverKb = preset.For(r.Kind).ShrinkOverKb,
        }).ToArray();
        return config;
    }
}
