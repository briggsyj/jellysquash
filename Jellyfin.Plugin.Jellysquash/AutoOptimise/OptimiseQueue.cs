using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Jellysquash.AutoOptimise;

/// <summary>
/// De-duplicating background queue processed one image at a time (design D11).
/// </summary>
public sealed class OptimiseQueue
{
    private readonly Channel<ArtworkImage> _channel = Channel.CreateUnbounded<ArtworkImage>(); // multi-reader variant: supports Reader.Count
    private readonly ConcurrentDictionary<string, byte> _pending = new(StringComparer.Ordinal);
    private readonly Func<ArtworkImage, CancellationToken, FileResult> _process;
    private readonly Action? _onDrained;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OptimiseQueue"/> class.
    /// </summary>
    /// <param name="process">Processes one image.</param>
    /// <param name="onDrained">Called each time the queue empties (saves stores).</param>
    /// <param name="logger">Logger.</param>
    public OptimiseQueue(Func<ArtworkImage, CancellationToken, FileResult> process, Action? onDrained, ILogger logger)
    {
        _process = process;
        _onDrained = onDrained;
        _logger = logger;
    }

    /// <summary>Gets the number of images waiting.</summary>
    public int PendingCount => _pending.Count;

    /// <summary>
    /// Queues an image unless it is already waiting. Never blocks.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <returns><c>true</c> if queued, <c>false</c> if it was already waiting.</returns>
    public bool Enqueue(ArtworkImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!_pending.TryAdd(image.Path, 0))
        {
            return false;
        }

        if (!_channel.Writer.TryWrite(image))
        {
            _pending.TryRemove(image.Path, out _);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Processes queued images until cancelled. Logs an info summary each time the queue drains.
    /// </summary>
    /// <param name="cancellationToken">Stops the loop; the current image finishes or rolls back.</param>
    /// <returns>A task that ends when cancelled.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var summary = new RunSummary();
        try
        {
            await foreach (var image in _channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                // Remove first: a change that arrives while we work is queued again, not lost.
                _pending.TryRemove(image.Path, out _);
                try
                {
                    summary.Add(_process(image, cancellationToken));
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Jellysquash: auto-optimise failed for {Path}", image.Path);
                    summary.Add(new FileResult(image, FileOutcome.Failed, Error: ex.Message));
                }

                if (_channel.Reader.Count == 0)
                {
                    Drained();
                    if (summary.Resized + summary.Failed > 0)
                    {
                        _logger.LogInformation("{Summary}", summary.Describe("auto-optimise", cancelled: false));
                        summary = new RunSummary();
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutting down. Unprocessed images are picked up by the next manual run.
            Drained();
        }
    }

    private void Drained()
    {
        try
        {
            _onDrained?.Invoke();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Jellysquash: could not save activity");
        }
    }
}
