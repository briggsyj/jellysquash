using System;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Library;
using Jellyfin.Plugin.Jellysquash.Reporting;

namespace Jellyfin.Plugin.Jellysquash.Tasks;

/// <summary>
/// Runs a per-image action over the whole library with bounded parallelism and progress,
/// skipping files unchanged since they were last checked (design D7).
/// </summary>
public class ArtworkRunner
{
    private readonly ArtworkEnumerator _enumerator;
    private readonly ArtworkOptimiser _optimiser;
    private readonly CheckedFiles _checked;

    /// <summary>
    /// Initializes a new instance of the <see cref="ArtworkRunner"/> class.
    /// </summary>
    /// <param name="enumerator">Library artwork enumerator.</param>
    /// <param name="optimiser">Optimiser, for the rules.</param>
    /// <param name="checkedFiles">Files already checked.</param>
    public ArtworkRunner(ArtworkEnumerator enumerator, ArtworkOptimiser optimiser, CheckedFiles checkedFiles)
    {
        _enumerator = enumerator;
        _optimiser = optimiser;
        _checked = checkedFiles;
    }

    /// <summary>
    /// Runs <paramref name="action"/> for every image that changed since it was last checked.
    /// </summary>
    /// <param name="action">Work for one image.</param>
    /// <param name="onResult">Receives each result, including unchanged ones (called concurrently).</param>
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
        try
        {
            await Parallel.ForEachAsync(images, options, (image, token) =>
            {
                var hash = _optimiser.RuleFor(image.Kind).Hash;
                FileResult result;
                if (_checked.IsUnchanged(image.Path, hash))
                {
                    result = new FileResult(image, FileOutcome.Unchanged);
                }
                else
                {
                    try
                    {
                        result = action(image, token);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // One bad image must never stop the run.
                        result = new FileResult(image, FileOutcome.Failed, Error: ex.Message);
                    }

                    _checked.Record(result, hash);
                }

                onResult(result);
                return ValueTask.CompletedTask;
            }).ConfigureAwait(false);
        }
        finally
        {
            _checked.Flush();
        }

        progress.Report(100);
    }
}
