using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Jellysquash.Reporting;
using Jellyfin.Plugin.Jellysquash.Tasks;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Jellysquash.AutoOptimise;

/// <summary>
/// Queues one read-only scan after install, when no report exists yet (design D8).
/// </summary>
public sealed class StartupScan : IHostedService, IDisposable
{
    private readonly ITaskManager _taskManager;
    private readonly ScanReportStore _store;
    private readonly ILogger<StartupScan> _logger;
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="StartupScan"/> class.
    /// </summary>
    /// <param name="taskManager">Task manager.</param>
    /// <param name="store">Report store.</param>
    /// <param name="logger">Logger.</param>
    public StartupScan(ITaskManager taskManager, ScanReportStore store, ILogger<StartupScan> logger)
    {
        _taskManager = taskManager;
        _store = store;
        _logger = logger;
    }

    /// <summary>Gets or sets the wait between checks for the task to be registered.</summary>
    internal TimeSpan Delay { get; set; } = TimeSpan.FromSeconds(30);

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_store.Exists)
        {
            _ = Task.Run(() => QueueWhenReadyAsync(_stopping.Token), CancellationToken.None);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => _stopping.CancelAsync();

    /// <inheritdoc />
    public void Dispose() => _stopping.Dispose();

    internal async Task QueueWhenReadyAsync(CancellationToken cancellationToken)
    {
        try
        {
            // Jellyfin registers scheduled tasks after plugins start: wait for ours.
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(Delay, cancellationToken).ConfigureAwait(false);
                if (_store.Exists)
                {
                    return;
                }

                if (_taskManager.ScheduledTasks.Any(t => t.ScheduledTask.Key == ScanArtworkTask.TaskKey))
                {
                    _logger.LogInformation("Jellysquash: no scan yet, running Scan artwork once");
                    _taskManager.QueueIfNotRunning<ScanArtworkTask>();
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Server stopping.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Jellysquash: could not queue the first scan");
        }
    }
}
