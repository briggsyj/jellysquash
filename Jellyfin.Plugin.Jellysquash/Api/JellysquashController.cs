using System.Net.Mime;
using Jellyfin.Plugin.Jellysquash.Tasks;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Jellysquash.Api;

/// <summary>
/// Serves the latest scan report to the settings page. Administrators only.
/// </summary>
[ApiController]
[Route("Jellysquash")]
[Authorize(Policy = Policies.RequiresElevation)]
public class JellysquashController : ControllerBase
{
    private readonly ScanReportStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="JellysquashController"/> class.
    /// </summary>
    /// <param name="store">Report store.</param>
    public JellysquashController(ScanReportStore store)
    {
        _store = store;
    }

    /// <summary>Gets the latest scan report.</summary>
    /// <response code="200">The report.</response>
    /// <response code="204">No scan has run yet.</response>
    /// <returns>The report JSON.</returns>
    [HttpGet("ScanReport")]
    [Produces(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult GetScanReport()
    {
        var json = _store.LoadJson();
        return json is null ? NoContent() : Content(json, MediaTypeNames.Application.Json);
    }
}
