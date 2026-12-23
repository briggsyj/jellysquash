using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mime;
using System.Threading;
using Jellyfin.Plugin.Jellysquash.Attention;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Library;
using Jellyfin.Plugin.Jellysquash.Reporting;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Tasks;
using MediaBrowser.Model.Tasks;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Jellysquash.Api;

/// <summary>A picture under Needs attention.</summary>
/// <param name="Path">File path.</param>
public sealed record AttentionRequest(string Path);

/// <summary>A recompression to preview or save.</summary>
/// <param name="Path">File path.</param>
/// <param name="Width">Width.</param>
/// <param name="Quality">Quality.</param>
/// <param name="Stamp">The preview's stamp, when saving.</param>
public sealed record RecompressRequest(string Path, int Width, int Quality, string? Stamp = null);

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
/// <param name="Presets">Presets, smallest first.</param>
/// <param name="DefaultPreset">Name of the default preset.</param>
public sealed record PluginInfo(int ProcessorCount, int AutomaticImagesAtOnce, IReadOnlyList<RowInfo> Rows, IReadOnlyList<Preset> Presets, string DefaultPreset);

/// <summary>A Jellysquash task that is running now.</summary>
/// <param name="Task">"Scan", "Optimise" or "Redownload".</param>
/// <param name="Name">Task name.</param>
/// <param name="Progress">Progress, 0-100.</param>
public sealed record RunningTask(string Task, string Name, double Progress);

/// <summary>Images smaller than the current limits that could be downloaded again.</summary>
/// <param name="Count">Number of images.</param>
/// <param name="Estimated">How many of them were guessed (shrunk by 0.1 or 0.2, no record).</param>
/// <param name="Kinds">Count per row.</param>
public sealed record RedownloadSummary(int Count, int Estimated, Dictionary<ArtworkKind, int> Kinds);

/// <summary>Everything the settings page shows about past work.</summary>
/// <param name="LastScan">Last scan or optimise report, or <c>null</c>.</param>
/// <param name="ImagesOptimised">Optimised images in the library now.</param>
/// <param name="BytesSaved">Space the library saves now, against the first originals.</param>
/// <param name="Failed">Images under Needs attention that failed.</param>
/// <param name="Recent">Recent activity, newest first.</param>
/// <param name="NeedsAttention">Images that failed or are over target, newest first.</param>
/// <param name="ScanUpToDate">Whether the last scan used the current settings.</param>
/// <param name="Running">The Jellysquash task running now, or <c>null</c>.</param>
/// <param name="Redownload">Images that could be downloaded again.</param>
/// <param name="LastRedownload">Result of the last "Download artwork again", or <c>null</c>.</param>
/// <param name="Ignored">Images the administrator ignored, newest first.</param>
public sealed record ActivityReport(ScanReport? LastScan, long ImagesOptimised, long BytesSaved, int Failed, IReadOnlyList<ActivityEntry> Recent, IReadOnlyList<AttentionEntry> NeedsAttention, bool ScanUpToDate, RunningTask? Running, RedownloadSummary Redownload, RedownloadReport? LastRedownload, IReadOnlyList<AttentionEntry> Ignored);

/// <summary>
/// Serves reports and row facts to the settings page. Administrators only.
/// </summary>
[ApiController]
[Route("Jellysquash")]
[Authorize(Policy = Policies.RequiresElevation)]
public class JellysquashController : ControllerBase
{
    private static readonly Dictionary<string, string> _taskKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Scan"] = ScanArtworkTask.TaskKey,
        ["Optimise"] = OptimiseArtworkTask.TaskKey,
        ["Redownload"] = RedownloadArtworkTask.TaskKey,
    };

    private readonly ScanReportStore _store;
    private readonly ActivityStore _activity;
    private readonly ShrunkFiles _shrunk;
    private readonly RedownloadReportStore _redownload;
    private readonly ITaskManager _taskManager;
    private readonly RedownloadScope _scope;
    private readonly Func<PluginConfiguration> _config;
    private readonly UserChoices _choices;
    private readonly AttentionService _attention;

    /// <summary>
    /// Initializes a new instance of the <see cref="JellysquashController"/> class.
    /// </summary>
    /// <param name="store">Report store.</param>
    /// <param name="activity">Activity store.</param>
    /// <param name="shrunk">Shrunk images.</param>
    /// <param name="redownload">Last re-download report.</param>
    /// <param name="taskManager">Task manager.</param>
    /// <param name="scope">Which images can be downloaded again.</param>
    /// <param name="config">Settings.</param>
    /// <param name="choices">Ignored images.</param>
    /// <param name="attention">Actions on images that need attention.</param>
    public JellysquashController(ScanReportStore store, ActivityStore activity, ShrunkFiles shrunk, RedownloadReportStore redownload, ITaskManager taskManager, RedownloadScope scope, Func<PluginConfiguration> config, UserChoices choices, AttentionService attention)
    {
        _choices = choices;
        _attention = attention;
        _store = store;
        _activity = activity;
        _shrunk = shrunk;
        _redownload = redownload;
        _taskManager = taskManager;
        _scope = scope;
        _config = config;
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
        var config = _config();
        var scan = _store.Load();
        var candidates = RedownloadArtworkTask.Candidates(_shrunk, _scope, config, _choices);
        return new ActivityReport(
            scan,
            data.LibraryImages,
            data.LibraryBytesSaved,
            attention.Count(a => a.Error is not null),
            data.Recent,
            attention,
            scan is not null && string.Equals(scan.SettingsHash, config.SettingsHash(), StringComparison.Ordinal),
            Running(),
            new RedownloadSummary(
                candidates.Count,
                candidates.Count(c => c.Entry.Estimated),
                candidates.GroupBy(c => c.Entry.Kind).ToDictionary(g => g.Key, g => g.Count())),
            _redownload.Load(),
            _choices.Ignored());
    }

    /// <summary>Starts a Jellysquash task: Scan, Optimise or Redownload.</summary>
    /// <param name="task">The task.</param>
    /// <response code="204">Started.</response>
    /// <response code="404">No such task.</response>
    /// <response code="409">A Jellysquash task is already running.</response>
    /// <returns>No content.</returns>
    [HttpPost("Run/{task}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult Start([FromRoute] string task)
    {
        if (!_taskKeys.TryGetValue(task, out var key) || Worker(key) is not { } worker)
        {
            return NotFound();
        }

        if (Running() is not null)
        {
            return Conflict();
        }

        _taskManager.QueueScheduledTask(worker.ScheduledTask, new TaskOptions());
        return NoContent();
    }

    /// <summary>Stops the running Jellysquash task. Work already done stays done.</summary>
    /// <response code="204">Stopped, or nothing was running.</response>
    /// <returns>No content.</returns>
    [HttpDelete("Run")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public ActionResult Stop()
    {
        foreach (var worker in Workers().Where(w => w.State != TaskState.Idle))
        {
            _taskManager.Cancel(worker);
        }

        return NoContent();
    }

    /// <summary>Gets a picture under Needs attention, to recompress it.</summary>
    /// <param name="path">File path.</param>
    /// <response code="200">Done.</response>
    /// <response code="409">It cannot be done; the body says why.</response>
    /// <returns>The picture.</returns>
    [HttpGet("Attention/Picture")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult<CurrentPicture> Picture([FromQuery] string path)
    {
        try
        {
            return _attention.Current(path);
        }
        catch (AttentionException ex)
        {
            return Conflict(ex.Message);
        }
    }

    /// <summary>Recompresses a picture without saving it.</summary>
    /// <param name="request">The picture.</param>
    /// <response code="200">Done.</response>
    /// <response code="409">It cannot be done; the body says why.</response>
    /// <returns>The picture.</returns>
    [HttpPost("Attention/Preview")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult<PicturePreview> Preview([FromBody] RecompressRequest request)
    {
        try
        {
            return _attention.Preview(request.Path, request.Width, request.Quality);
        }
        catch (AttentionException ex)
        {
            return Conflict(ex.Message);
        }
    }

    /// <summary>Saves a previewed recompression.</summary>
    /// <param name="request">The picture.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <response code="204">Done.</response>
    /// <response code="409">It cannot be done; the body says why.</response>
    /// <returns>No content.</returns>
    [HttpPost("Attention/Save")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult Save([FromBody] RecompressRequest request, CancellationToken cancellationToken)
    {
        try
        {
            _attention.Save(request.Path, request.Width, request.Quality, request.Stamp ?? string.Empty, cancellationToken);
            return NoContent();
        }
        catch (AttentionException ex)
        {
            return Conflict(ex.Message);
        }
    }

    /// <summary>Ignores a picture until it changes.</summary>
    /// <param name="request">The picture.</param>
    /// <response code="204">Done.</response>
    /// <response code="409">It cannot be done; the body says why.</response>
    /// <returns>No content.</returns>
    [HttpPost("Attention/Ignore")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult Ignore([FromBody] AttentionRequest request)
    {
        try
        {
            _attention.Ignore(request.Path);
            return NoContent();
        }
        catch (AttentionException ex)
        {
            return Conflict(ex.Message);
        }
    }

    /// <summary>Lists an ignored picture again.</summary>
    /// <param name="request">The picture.</param>
    /// <response code="204">Done.</response>
    /// <response code="409">It cannot be done; the body says why.</response>
    /// <returns>No content.</returns>
    [HttpPost("Attention/Restore")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult Restore([FromBody] AttentionRequest request)
    {
        try
        {
            _attention.Restore(request.Path);
            return NoContent();
        }
        catch (AttentionException ex)
        {
            return Conflict(ex.Message);
        }
    }

    private IEnumerable<IScheduledTaskWorker> Workers() => _taskManager.ScheduledTasks.Where(w => _taskKeys.ContainsValue(w.ScheduledTask.Key));

    private IScheduledTaskWorker? Worker(string key) => _taskManager.ScheduledTasks.FirstOrDefault(w => w.ScheduledTask.Key == key);

    private RunningTask? Running()
    {
        var worker = Workers().FirstOrDefault(w => w.State != TaskState.Idle);
        return worker is null ? null : new RunningTask(_taskKeys.First(kv => kv.Value == worker.ScheduledTask.Key).Key, worker.Name, worker.CurrentProgress ?? 0);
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
        KindInfo.All.Select(k => new RowInfo(k.Kind, k.Label, k.Description, k.RatioWidth, k.RatioHeight, k.Formats, ArtworkRule.DefaultFor(k))).ToList(),
        Presets.All,
        Presets.DefaultName);
}
