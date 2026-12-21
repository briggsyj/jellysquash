using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Jellysquash.Configuration;
using MediaBrowser.Model.Plugins;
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
        foreach (Match row in Regex.Matches(html, @"\['[^']+', '(\w+)', (true|false)\]"))
        {
            var prefix = row.Groups[1].Value;
            ids.Add(prefix + "MaxWidth");
            ids.Add(prefix + "Quality");
            if (row.Groups[2].Value == "true")
            {
                ids.Add(prefix + "MaxHeight");
            }
        }

        var settings = typeof(PluginConfiguration)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(p => p.CanWrite)
            .Select(p => p.Name);

        Assert.All(settings, name => Assert.Contains(name, ids));
    }

    [Fact]
    public void Page_uses_the_plugin_guid()
    {
        Assert.Contains(Plugin.PluginGuid, Html(), System.StringComparison.Ordinal);
    }
}
