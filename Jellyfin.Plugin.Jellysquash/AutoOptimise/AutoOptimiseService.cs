using System;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Library;
using Jellyfin.Plugin.Jellysquash.Reporting;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Jellysquash.AutoOptimise;

/// <summary>
/// Optimises artwork as soon as Jellyfin saves it (spec artwork-auto-optimise, design D11).
/// </summary>
public sealed class AutoOptimiseService : IHostedService, IDisposable
{
    private readonly ILibraryManager _libraryManager;
    private readonly Func<PluginConfiguration> _config;
    private readonly ILogger<AutoOptimiseService> _logger;
    private readonly OptimiseQueue _queue;
    private CancellationTokenSource? _stopping;
    private Task? _worker;

    /// <summary>
    /// Initializes a new instance of the <see cref="AutoOptimiseService"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="optimiser">Optimiser.</param>
    /// <param name="checkedFiles">Files already checked.</param>
    /// <param name="activity">Activity store.</param>
    /// <param name="shrunk">Shrunk images.</param>
    /// <param name="config">Settings.</param>
    /// <param name="logger">Logger.</param>
    public AutoOptimiseService(
        ILibraryManager libraryManager,
        ArtworkOptimiser optimiser,
        CheckedFiles checkedFiles,
        ActivityStore activity,
        ShrunkFiles shrunk,
        Func<PluginConfiguration> config,
        ILogger<AutoOptimiseService> logger)
    {
        ArgumentNullException.ThrowIfNull(optimiser);
        ArgumentNullException.ThrowIfNull(checkedFiles);
        ArgumentNullException.ThrowIfNull(activity);
        _libraryManager = libraryManager;
        _config = config;
        _logger = logger;
        _queue = new OptimiseQueue(
            (image, token) =>
            {
                if (!_config().AutoOptimise)
                {
                    return new FileResult(image, FileOutcome.Excluded);
                }

                var hash = optimiser.RuleFor(image.Kind).Hash;
                if (checkedFiles.IsUnchanged(image.Path, hash))
                {
                    return new FileResult(image, FileOutcome.Unchanged);
                }

                var result = optimiser.Optimise(image, token);
                checkedFiles.Record(result, hash);
                activity.Record(result, ProcessedBy.Automatic);
                shrunk.Record(result, optimiser.RuleFor(image.Kind));
                return result;
            },
            () =>
            {
                checkedFiles.Flush();
                activity.Flush();
                shrunk.Flush();
            },
            logger);
    }

    /// <summary>Gets the queue (for tests and diagnostics).</summary>
    internal OptimiseQueue Queue => _queue;

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _stopping = new CancellationTokenSource();
        _worker = Task.Run(RunWorkerAsync, CancellationToken.None);
        _libraryManager.ItemUpdated += OnItemUpdated;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _libraryManager.ItemUpdated -= OnItemUpdated;
        if (_stopping is null || _worker is null)
        {
            return;
        }

        await _stopping.CancelAsync().ConfigureAwait(false);
        await _worker.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task RunWorkerAsync()
    {
        try
        {
            await _queue.RunAsync(_stopping!.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Jellysquash: auto-optimise worker stopped; new artwork will not be optimised until restart");
        }
    }

    /// <inheritdoc />
    public void Dispose() => _stopping?.Dispose();

    /// <summary>
    /// Runs on Jellyfin's thread: must only queue and return.
    /// </summary>
    internal void OnItemUpdated(object? sender, ItemChangeEventArgs e)
    {
        try
        {
            // Our own record updates after optimising would queue the item again.
            if (SelfUpdate.Active || e?.Item is null || !e.UpdateReason.HasFlag(ItemUpdateType.ImageUpdate) || !_config().AutoOptimise)
            {
                return;
            }

            foreach (var image in ArtworkEnumerator.ImagesOf(e.Item))
            {
                _queue.Enqueue(image);
            }
        }
        catch (Exception ex)
        {
            // Never let a plugin error break Jellyfin's update.
            _logger.LogWarning(ex, "Jellysquash: could not queue artwork for auto-optimise");
        }
    }
}
