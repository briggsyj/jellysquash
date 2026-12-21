using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Jellysquash.Tasks;

/// <summary>
/// "Scan artwork": reports oversized artwork without changing anything.
/// </summary>
public class ScanArtworkTask : IScheduledTask
{
    private readonly ArtworkRunner _runner;
    private readonly ArtworkOptimiser _optimiser;
    private readonly ScanReportStore _store;
    private readonly Func<PluginConfiguration> _config;
    private readonly ILogger<ScanArtworkTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScanArtworkTask"/> class.
    /// </summary>
    /// <param name="runner">Runner.</param>
    /// <param name="optimiser">Optimiser (used read-only).</param>
    /// <param name="store">Report store.</param>
    /// <param name="config">Settings.</param>
    /// <param name="logger">Logger.</param>
    public ScanArtworkTask(ArtworkRunner runner, ArtworkOptimiser optimiser, ScanReportStore store, Func<PluginConfiguration> config, ILogger<ScanArtworkTask> logger)
    {
        _runner = runner;
        _optimiser = optimiser;
        _store = store;
        _config = config;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Scan artwork";

    /// <inheritdoc />
    public string Key => "JellysquashScanArtwork";

    /// <inheritdoc />
    public string Description => "Lists artwork over the Jellysquash size limits and the estimated saving. Changes nothing.";

    /// <inheritdoc />
    public string Category => "Jellysquash";

    /// <summary>Gets the report from the most recent run in this process.</summary>
    public ScanReport? LastReport { get; private set; }

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var results = new ConcurrentBag<FileResult>();
        var cancelled = false;
        try
        {
            await _runner.RunAsync((image, _) => _optimiser.Examine(image), results.Add, _config().EffectiveParallelism, progress, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
            throw;
        }
        finally
        {
            var report = ScanReport.From(results, cancelled, DateTime.UtcNow);
            LastReport = report;
            _store.Save(report);
            _logger.LogInformation("{Summary}", report.Describe());
        }
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => [];
}
