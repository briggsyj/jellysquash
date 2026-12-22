using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mime;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Reporting;
using Jellyfin.Plugin.Jellysquash.Rules;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Jellysquash.Api;

/// <summary>One row's fixed facts for the settings page.</summary>
/// <param name="Kind">Row.</param>
/// <param name="Label">Name.</param>
/// <param name="Description">Description.</param>
/// <param name="RatioWidth">Shape width, 0 when not fixed.</param>
/// <param name="RatioHeight">Shape height, 0 when not fixed.</param>
/// <param name="Formats">Allowed formats, default first.</param>
/// <param name="Defaults">Default settings.</param>
public sealed record RowInfo(ArtworkKind Kind, string Label, string Description, int RatioWidth, int RatioHeight, IReadOnlyList<OutputFormat> Formats, ArtworkRule Defaults);

/// <summary>Fixed facts for the settings page.</summary>
/// <param name="ProcessorCount">CPU cores Jellyfin can use.</param>
/// <param name="AutomaticImagesAtOnce">Images at once when the setting is empty.</param>
/// <param name="Rows">Rows, in page order.</param>
public sealed record PluginInfo(int ProcessorCount, int AutomaticImagesAtOnce, IReadOnlyList<RowInfo> Rows);

/// <summary>Everything the settings page shows about past work.</summary>
/// <param name="LastScan">Last scan or optimise report, or <c>null</c>.</param>
/// <param name="ImagesOptimised">Images optimised since install.</param>
/// <param name="BytesSaved">Bytes saved since install.</param>
/// <param name="Failed">Images under Needs attention that failed.</param>
/// <param name="Recent">Recent activity, newest first.</param>
/// <param name="NeedsAttention">Images that failed or are over target, newest first.</param>
public sealed record ActivityReport(ScanReport? LastScan, long ImagesOptimised, long BytesSaved, int Failed, IReadOnlyList<ActivityEntry> Recent, IReadOnlyList<AttentionEntry> NeedsAttention);

/// <summary>
/// Serves reports and row facts to the settings page. Administrators only.
/// </summary>
[ApiController]
[Route("Jellysquash")]
[Authorize(Policy = Policies.RequiresElevation)]
public class JellysquashController : ControllerBase
{
    private readonly ScanReportStore _store;
    private readonly ActivityStore _activity;

    /// <summary>
    /// Initializes a new instance of the <see cref="JellysquashController"/> class.
    /// </summary>
    /// <param name="store">Report store.</param>
    /// <param name="activity">Activity store.</param>
    public JellysquashController(ScanReportStore store, ActivityStore activity)
    {
        _store = store;
        _activity = activity;
    }

    /// <summary>Gets the last scan, the running totals, recent activity and images that need attention.</summary>
    /// <response code="200">The report.</response>
    /// <returns>The report.</returns>
    [HttpGet("Report")]
    [Produces(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<ActivityReport> GetReport()
    {
        var data = _activity.Snapshot();
        var attention = data.NeedsAttention.Values.OrderByDescending(a => a.TimeUtc).ToList();
        return new ActivityReport(
            _store.Load(),
            data.ImagesOptimised,
            data.BytesSaved,
            attention.Count(a => a.Error is not null),
            data.Recent,
            attention);
    }

    /// <summary>Gets the rows and the automatic "Images processed at the same time".</summary>
    /// <response code="200">The facts.</response>
    /// <returns>The facts.</returns>
    [HttpGet("Info")]
    [Produces(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<PluginInfo> GetInfo() => new PluginInfo(
        Environment.ProcessorCount,
        PluginConfiguration.AutomaticImagesAtOnce,
        KindInfo.All.Select(k => new RowInfo(k.Kind, k.Label, k.Description, k.RatioWidth, k.RatioHeight, k.Formats, ArtworkRule.DefaultFor(k))).ToList());
}
