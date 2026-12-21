using System;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Library;

namespace Jellyfin.Plugin.Jellysquash.Tasks;

/// <summary>
/// Runs a per-image action over the whole library with bounded parallelism and progress.
/// </summary>
public class ArtworkRunner
{
    private readonly ArtworkEnumerator _enumerator;

    /// <summary>
    /// Initializes a new instance of the <see cref="ArtworkRunner"/> class.
    /// </summary>
    /// <param name="enumerator">Library artwork enumerator.</param>
    public ArtworkRunner(ArtworkEnumerator enumerator)
    {
        _enumerator = enumerator;
    }

    /// <summary>
    /// Runs <paramref name="action"/> for every image.
    /// </summary>
    /// <param name="action">Work for one image; its result is passed to <paramref name="onResult"/>.</param>
    /// <param name="onResult">Receives each result (called concurrently).</param>
    /// <param name="parallelism">Images processed at once.</param>
    /// <param name="progress">Progress, 0-100.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when every image is done, or throws when cancelled.</returns>
    public async Task RunAsync(
        Func<ArtworkImage, CancellationToken, FileResult> action,
        Action<FileResult> onResult,
        int parallelism,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(onResult);
        ArgumentNullException.ThrowIfNull(progress);

        var total = Math.Max(1, _enumerator.CountItems());
        var done = 0;
        progress.Report(0);

        var images = _enumerator.Enumerate(
            () => progress.Report(Math.Min(100d, 100d * Interlocked.Increment(ref done) / total)),
            cancellationToken);

        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, parallelism), CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(images, options, (image, token) =>
        {
            FileResult result;
            try
            {
                result = action(image, token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad image must never stop the run.
                result = new FileResult(image.Path, Rules.ImageCategory.Excluded, FileOutcome.Failed, Error: ex.Message);
            }

            onResult(result);
            return ValueTask.CompletedTask;
        }).ConfigureAwait(false);

        progress.Report(100);
    }
}
