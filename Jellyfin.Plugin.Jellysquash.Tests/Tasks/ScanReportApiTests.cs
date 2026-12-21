using System;
using System.IO;
using Jellyfin.Plugin.Jellysquash.Api;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Tasks;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Tasks;

using Imaging = Jellyfin.Plugin.Jellysquash.Imaging;

public sealed class ScanReportApiTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void No_scan_yet_returns_204()
    {
        var controller = new JellysquashController(new ScanReportStore(() => _dir.Path));
        Assert.IsType<NoContentResult>(controller.GetScanReport());
    }

    [Fact]
    public void Returns_saved_report_with_enum_names()
    {
        var store = new ScanReportStore(() => Path.Combine(_dir.Path, "data"));
        store.Save(ScanReport.From(
            [new Imaging.FileResult("/m/folder.jpg", ImageCategory.Poster, FileOutcome.WouldResize, 2000, 3000, 1000, 1000, 1500, 250)],
            cancelled: false,
            new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc)));

        var result = Assert.IsType<ContentResult>(new JellysquashController(store).GetScanReport());

        Assert.Equal("application/json", result.ContentType);
        Assert.Contains("\"Poster\"", result.Content, StringComparison.Ordinal);
        Assert.Equal(1, store.Load()!.Oversized);
        Assert.Equal(ImageCategory.Poster, store.Load()!.Entries[0].Category);
    }

    [Fact]
    public void Endpoint_requires_admin()
    {
        var attribute = (AuthorizeAttribute)Attribute.GetCustomAttribute(typeof(JellysquashController), typeof(AuthorizeAttribute))!;
        Assert.Equal("RequiresElevation", attribute.Policy);
    }
}
