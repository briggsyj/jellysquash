using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Jellysquash.Tasks;

/// <summary>
/// "Optimise artwork": resizes and re-compresses every image over the limits.
/// </summary>
public class OptimiseArtworkTask : IScheduledTask
{
    private readonly ArtworkRunner _runner;
    private readonly ArtworkOptimiser _optimiser;
    private readonly Func<PluginConfiguration> _config;
    private readonly ILogger<OptimiseArtworkTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OptimiseArtworkTask"/> class.
    /// </summary>
    /// <param name="runner">Runner.</param>
    /// <param name="optimiser">Optimiser.</param>
    /// <param name="config">Settings.</param>
    /// <param name="logger">Logger.</param>
    public OptimiseArtworkTask(ArtworkRunner runner, ArtworkOptimiser optimiser, Func<PluginConfiguration> config, ILogger<OptimiseArtworkTask> logger)
    {
        _runner = runner;
        _optimiser = optimiser;
        _config = config;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Optimise artwork";

    /// <inheritdoc />
    public string Key => "JellysquashOptimiseArtwork";

    /// <inheritdoc />
    public string Description => "Resizes and re-compresses artwork over the Jellysquash size limits.";

    /// <inheritdoc />
    public string Category => "Jellysquash";

    /// <summary>Gets the totals of the most recent run in this process.</summary>
    public RunSummary? LastSummary { get; private set; }

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var summary = new RunSummary();
        LastSummary = summary;
        var cancelled = false;
        try
        {
            await _runner.RunAsync(_optimiser.Optimise, summary.Add, _config().EffectiveParallelism, progress, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
            throw;
        }
        finally
        {
            _logger.LogInformation("{Summary}", summary.Describe(Name, cancelled));
        }
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => [];
}
