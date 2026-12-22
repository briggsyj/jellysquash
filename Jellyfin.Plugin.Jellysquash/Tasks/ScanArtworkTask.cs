using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Reporting;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Jellysquash.Tasks;

/// <summary>
/// "Scan artwork": reports artwork over the limits without changing anything.
/// </summary>
public class ScanArtworkTask : IScheduledTask
{
    /// <summary>The task's key.</summary>
    public const string TaskKey = "JellysquashScanArtwork";

    private readonly ArtworkRunner _runner;
    private readonly ArtworkOptimiser _optimiser;
    private readonly ScanReportStore _store;
    private readonly ActivityStore _activity;
    private readonly Func<PluginConfiguration> _config;
    private readonly ILogger<ScanArtworkTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScanArtworkTask"/> class.
    /// </summary>
    /// <param name="runner">Runner.</param>
    /// <param name="optimiser">Optimiser (used read-only).</param>
    /// <param name="store">Report store.</param>
    /// <param name="activity">Activity store.</param>
    /// <param name="config">Settings.</param>
    /// <param name="logger">Logger.</param>
    public ScanArtworkTask(ArtworkRunner runner, ArtworkOptimiser optimiser, ScanReportStore store, ActivityStore activity, Func<PluginConfiguration> config, ILogger<ScanArtworkTask> logger)
    {
        _runner = runner;
        _optimiser = optimiser;
        _store = store;
        _activity = activity;
        _config = config;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Scan artwork";

    /// <inheritdoc />
    public string Key => TaskKey;

    /// <inheritdoc />
    public string Description => "Lists artwork over the limits and the space it would save. Changes nothing.";

    /// <inheritdoc />
    public string Category => "Jellysquash";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var results = new ConcurrentBag<FileResult>();
        var cancelled = false;
        try
        {
            await _runner.RunAsync(
                (image, _) => _optimiser.Examine(image),
                r =>
                {
                    results.Add(r);
                    _activity.Record(r, ProcessedBy.ScanTask);
                },
                _config().EffectiveImagesAtOnce,
                progress,
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
            throw;
        }
        finally
        {
            var report = ScanReport.From(results, Name, cancelled, DateTime.UtcNow);
            _store.Save(report);
            _activity.Flush();
            _logger.LogInformation("{Summary}", report.Describe());
        }
    }

    /// <summary>Weekly, Sunday 02:00, stopping after 4 hours (design D8).</summary>
    /// <returns>The default trigger.</returns>
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() =>
    [
        new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.WeeklyTrigger,
            DayOfWeek = DayOfWeek.Sunday,
            TimeOfDayTicks = TimeSpan.FromHours(2).Ticks,
            MaxRuntimeTicks = TimeSpan.FromHours(4).Ticks,
        },
    ];
}
