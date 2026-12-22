using NSubstitute;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests;

public class ConfigPageTests
{
    private static string Html()
    {
        var assembly = typeof(Plugin).Assembly;
        using var stream = assembly.GetManifestResourceStream("Jellyfin.Plugin.Jellysquash.Configuration.configPage.html");
        Assert.NotNull(stream);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [Fact]
    public void Page_has_a_field_for_every_setting()
    {
        var html = Html();
        var ids = Regex.Matches(html, "id=\"(\\w+)\"").Select(m => m.Groups[1].Value).ToHashSet();
        ids.Add("Rules"); // the "Artwork limits" table
        Assert.Contains("jsqRules", ids);
        foreach (var field in typeof(ArtworkRule).GetProperties().Where(p => p.Name != nameof(ArtworkRule.Kind)))
        {
            Assert.Contains("'" + field.Name + "'", html, System.StringComparison.Ordinal);
        }

        var settings = typeof(PluginConfiguration)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(p => p.CanWrite)
            .Select(p => p.Name);

        Assert.All(settings, name => Assert.Contains(name, ids));
    }

    [Fact]
    public void Page_uses_the_plugin_guid_and_api()
    {
        var html = Html();
        Assert.Contains(Plugin.PluginGuid, html, System.StringComparison.Ordinal);
        Assert.Contains("Jellysquash/Info", html, System.StringComparison.Ordinal);
        Assert.Contains("Jellysquash/Report", html, System.StringComparison.Ordinal);
    }

    [Fact]
    public void Sections_are_in_the_agreed_order()
    {
        var html = Html();
        string[] order = ["Last scan", "Needs attention", "Saved so far", "Recent activity", "Automatic", "STEP 1", "Performance", "Artwork limits", "Advanced"];
        var positions = order.Select(t => html.IndexOf(">" + t + "<", System.StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, positions);
        Assert.Equal(positions.Order(), positions);
    }
}

public class PluginPageTests
{
    [Fact]
    public void Settings_page_address_includes_the_version()
    {
        var paths = NSubstitute.Substitute.For<MediaBrowser.Common.Configuration.IApplicationPaths>();
        paths.PluginConfigurationsPath.Returns(System.IO.Path.GetTempPath());
        paths.PluginsPath.Returns(System.IO.Path.GetTempPath());
        var plugin = new Plugin(paths, NSubstitute.Substitute.For<MediaBrowser.Model.Serialization.IXmlSerializer>());

        var page = Assert.Single(plugin.GetPages());

        Assert.Equal("Jellysquash." + plugin.Version, page.Name);
        Assert.Equal("Jellysquash", page.DisplayName);
        Assert.Matches(@"^Jellysquash\.\d+\.\d+\.\d+\.\d+$", page.Name);
    }
}
