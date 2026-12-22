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
/// At startup, removes any saved schedule from the Jellysquash tasks and queues one
/// read-only scan when no report exists yet.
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
        _ = Task.Run(() => QueueWhenReadyAsync(_stopping.Token), CancellationToken.None);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => _stopping.CancelAsync();

    /// <inheritdoc />
    public void Dispose() => _stopping.Dispose();

    /// <summary>
    /// Removes any schedule saved for Jellysquash's tasks, such as 0.2's weekly scan:
    /// they now run only from the Jellysquash page.
    /// </summary>
    internal void RemoveSchedules()
    {
        foreach (var worker in _taskManager.ScheduledTasks.Where(t => t.ScheduledTask.Key is ScanArtworkTask.TaskKey or OptimiseArtworkTask.TaskKey or RedownloadArtworkTask.TaskKey or FixImageRecordsTask.TaskKey))
        {
            if (worker.Triggers.Count > 0)
            {
                _logger.LogInformation("Jellysquash: removing the schedule from {Task}", worker.Name);
                worker.Triggers = [];
            }
        }
    }

    internal async Task QueueWhenReadyAsync(CancellationToken cancellationToken)
    {
        try
        {
            // Jellyfin registers scheduled tasks after plugins start: wait for ours.
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(Delay, cancellationToken).ConfigureAwait(false);
                if (_taskManager.ScheduledTasks.Any(t => t.ScheduledTask.Key == ScanArtworkTask.TaskKey))
                {
                    RemoveSchedules();
                    if (_taskManager.ScheduledTasks.FirstOrDefault(t => t.ScheduledTask.Key == FixImageRecordsTask.TaskKey)?.ScheduledTask is FixImageRecordsTask { Done: false })
                    {
                        _logger.LogInformation("Jellysquash: correcting the records of artwork optimised by earlier versions");
                        _taskManager.QueueIfNotRunning<FixImageRecordsTask>();
                    }

                    if (!_store.Exists)
                    {
                        _logger.LogInformation("Jellysquash: no scan yet, running Scan artwork once");
                        _taskManager.QueueIfNotRunning<ScanArtworkTask>();
                    }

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
