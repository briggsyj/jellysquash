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
/// "Optimise artwork": finds and fixes artwork over the limits in one pass.
/// </summary>
public class OptimiseArtworkTask : IScheduledTask, IConfigurableScheduledTask
{
    /// <summary>The task's key.</summary>
    public const string TaskKey = "JellysquashOptimiseArtwork";

    private readonly ArtworkRunner _runner;
    private readonly ArtworkOptimiser _optimiser;
    private readonly ScanReportStore _store;
    private readonly ActivityStore _activity;
    private readonly ShrunkFiles _shrunk;
    private readonly Func<PluginConfiguration> _config;
    private readonly ILogger<OptimiseArtworkTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OptimiseArtworkTask"/> class.
    /// </summary>
    /// <param name="runner">Runner.</param>
    /// <param name="optimiser">Optimiser.</param>
    /// <param name="store">Report store, refreshed when the run ends.</param>
    /// <param name="activity">Activity store.</param>
    /// <param name="shrunk">Shrunk images.</param>
    /// <param name="config">Settings.</param>
    /// <param name="logger">Logger.</param>
    public OptimiseArtworkTask(ArtworkRunner runner, ArtworkOptimiser optimiser, ScanReportStore store, ActivityStore activity, ShrunkFiles shrunk, Func<PluginConfiguration> config, ILogger<OptimiseArtworkTask> logger)
    {
        _runner = runner;
        _optimiser = optimiser;
        _store = store;
        _activity = activity;
        _shrunk = shrunk;
        _config = config;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Optimise artwork";

    /// <inheritdoc />
    public string Key => TaskKey;

    /// <inheritdoc />
    public string Description => "Replaces artwork over the limits with smaller copies. Can't be undone. Started from the Jellysquash page.";

    /// <inheritdoc />
    public string Category => "Jellysquash";

    /// <inheritdoc />
    public bool IsHidden => true;

    /// <inheritdoc />
    public bool IsEnabled => true;

    /// <inheritdoc />
    public bool IsLogged => true;

    /// <summary>Gets the totals of the most recent run in this process.</summary>
    public RunSummary? LastSummary { get; private set; }

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var summary = new RunSummary();
        LastSummary = summary;
        var results = new ConcurrentBag<FileResult>();
        var cancelled = false;
        try
        {
            await _runner.RunAsync(
                _optimiser.Optimise,
                r =>
                {
                    summary.Add(r);
                    results.Add(r);
                    _activity.Record(r, ProcessedBy.OptimiseTask);
                    _shrunk.Record(r, _optimiser.RuleFor(r.Kind));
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
            _activity.Flush();
            _shrunk.Flush();
            if (!cancelled)
            {
                // Everything fixable was fixed: the last-scan figures now show what is left.
                _store.Save(ScanReport.From(results, Name, cancelled, DateTime.UtcNow) with { SettingsHash = _config().SettingsHash() });
            }

            _logger.LogInformation("{Summary}", summary.Describe(Name, cancelled));
        }
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => [];
}
