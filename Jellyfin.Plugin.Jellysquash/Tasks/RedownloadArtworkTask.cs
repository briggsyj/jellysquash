using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Library;
using Jellyfin.Plugin.Jellysquash.Reporting;
using Jellyfin.Plugin.Jellysquash.Rules;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Jellysquash.Tasks;

/// <summary>
/// "Download artwork again": after a move to larger limits, downloads images Jellysquash
/// shrank below them again from the metadata providers, then optimises the new copies
/// (spec artwork-redownload). Text metadata is left alone.
/// </summary>
public class RedownloadArtworkTask : IScheduledTask, IConfigurableScheduledTask
{
    /// <summary>The task's key.</summary>
    public const string TaskKey = "JellysquashRedownloadArtwork";

    private readonly ILibraryManager _libraryManager;
    private readonly IImageRefresher _refresher;
    private readonly ArtworkOptimiser _optimiser;
    private readonly CheckedFiles _checked;
    private readonly ActivityStore _activity;
    private readonly ShrunkFiles _shrunk;
    private readonly RedownloadReportStore _store;
    private readonly RedownloadScope _scope;
    private readonly Func<PluginConfiguration> _config;
    private readonly ILogger<RedownloadArtworkTask> _logger;
    private readonly UserChoices? _choices;

    /// <summary>
    /// Initializes a new instance of the <see cref="RedownloadArtworkTask"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="refresher">Image refresher.</param>
    /// <param name="optimiser">Optimiser.</param>
    /// <param name="checkedFiles">Files already checked.</param>
    /// <param name="activity">Activity store.</param>
    /// <param name="shrunk">Shrunk images.</param>
    /// <param name="store">Report store.</param>
    /// <param name="scope">Which images can be downloaded again.</param>
    /// <param name="config">Settings.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="choices">Pictures the administrator decided about.</param>
    public RedownloadArtworkTask(
        ILibraryManager libraryManager,
        IImageRefresher refresher,
        ArtworkOptimiser optimiser,
        CheckedFiles checkedFiles,
        ActivityStore activity,
        ShrunkFiles shrunk,
        RedownloadReportStore store,
        RedownloadScope scope,
        Func<PluginConfiguration> config,
        ILogger<RedownloadArtworkTask> logger,
        UserChoices? choices = null)
    {
        _choices = choices;
        _libraryManager = libraryManager;
        _refresher = refresher;
        _optimiser = optimiser;
        _checked = checkedFiles;
        _activity = activity;
        _shrunk = shrunk;
        _store = store;
        _scope = scope;
        _config = config;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Download artwork again";

    /// <inheritdoc />
    public string Key => TaskKey;

    /// <inheritdoc />
    public string Description => "Downloads artwork that was shrunk below the current limits again. Started from the Jellysquash page.";

    /// <inheritdoc />
    public string Category => "Jellysquash";

    /// <inheritdoc />
    public bool IsHidden => true;

    /// <inheritdoc />
    public bool IsEnabled => true;

    /// <inheritdoc />
    public bool IsLogged => true;

    /// <summary>Maps a row to the Jellyfin image type to download.</summary>
    /// <param name="kind">Row.</param>
    /// <returns>The image type, or <c>null</c> for chapter images.</returns>
    public static ImageType? ImageTypeOf(ArtworkKind kind) => kind switch
    {
        ArtworkKind.PrimaryVideo or ArtworkKind.PrimaryEpisode or ArtworkKind.PrimaryPerson or ArtworkKind.PrimaryMusic => ImageType.Primary,
        ArtworkKind.Art => ImageType.Art,
        ArtworkKind.Backdrop => ImageType.Backdrop,
        ArtworkKind.Banner => ImageType.Banner,
        ArtworkKind.Logo => ImageType.Logo,
        ArtworkKind.Thumb => ImageType.Thumb,
        ArtworkKind.Disc => ImageType.Disc,
        ArtworkKind.Box => ImageType.Box,
        ArtworkKind.BoxRear => ImageType.BoxRear,
        ArtworkKind.Screenshot => ImageType.Screenshot,
        ArtworkKind.Menu => ImageType.Menu,
        _ => null,
    };

    /// <summary>Lists the images "Download artwork again" would handle.</summary>
    /// <param name="shrunk">Shrunk images.</param>
    /// <param name="scope">Which images can be downloaded again.</param>
    /// <param name="config">Current settings.</param>
    /// <returns>The candidates.</returns>
    /// <param name="choices">Pictures ignored or recompressed by hand, which are left as they are.</param>
    public static List<RedownloadCandidate> Candidates(ShrunkFiles shrunk, RedownloadScope scope, PluginConfiguration config, UserChoices? choices = null)
    {
        ArgumentNullException.ThrowIfNull(shrunk);
        ArgumentNullException.ThrowIfNull(scope);
        return shrunk.Candidates(config).Where(c => ImageTypeOf(c.Entry.Kind) is not null && scope.Covers(c.Path) && choices?.IsDecided(c.Path) != true).ToList();
    }

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(progress);
        var config = _config();
        var candidates = Candidates(_shrunk, _scope, config, _choices);
        var items = candidates.GroupBy(c => c.Entry.ItemId).ToList();
        int replaced = 0, kept = 0, failed = 0, exact = 0, done = 0;
        var cancelled = false;
        progress.Report(0);
        try
        {
            // One item at a time, so the metadata providers are not flooded.
            foreach (var group in items)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (r, k, f, e) = await RedownloadItemAsync(group.Key, group.ToList(), config, cancellationToken).ConfigureAwait(false);
                replaced += r;
                exact += e;
                kept += k;
                failed += f;
                progress.Report(100d * ++done / Math.Max(1, items.Count));
            }
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
            throw;
        }
        finally
        {
            _checked.Flush();
            _activity.Flush();
            _shrunk.Flush();
            _store.Save(new RedownloadReport
            {
                GeneratedUtc = DateTime.UtcNow,
                Cancelled = cancelled,
                Requested = candidates.Count,
                Replaced = replaced,
                Kept = kept,
                Failed = failed,
                Exact = exact,
            });
            _logger.LogInformation(
                "Jellysquash Download artwork again {State}: {Replaced} replaced ({Exact} from the original's address), {Kept} kept (nothing larger), {Failed} failed, of {Requested}",
                cancelled ? "cancelled" : "finished",
                replaced,
                exact,
                kept,
                failed,
                candidates.Count);
        }

        progress.Report(100);
    }

    private async Task<(int Replaced, int Kept, int Failed, int Exact)> RedownloadItemAsync(Guid itemId, List<RedownloadCandidate> candidates, PluginConfiguration config, CancellationToken cancellationToken)
    {
        var item = _libraryManager.GetItemById(itemId);
        if (item is null)
        {
            return (0, 0, candidates.Count, 0);
        }

        var before = candidates.ToDictionary(c => c.Path, c => Stamp(c.Path), StringComparer.Ordinal);

        // First the exact original, from the address Jellyfin downloaded it from.
        var fromSource = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in candidates)
        {
            if (_shrunk.Sources.UrlFor(c.Path) is not { } url)
            {
                continue;
            }

            var type = ImageTypeOf(c.Entry.Kind)!.Value;
            try
            {
                using (SelfUpdate.Begin())
                {
                    await _refresher.SaveFromUrlAsync(item, type, IndexOf(item, type, c.Path), url, cancellationToken).ConfigureAwait(false);
                }

                fromSource.Add(c.Path);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogInformation("Jellysquash: could not download {Item}'s {Type} from its original address, asking the providers instead: {Error}", item.Name, type, ex.Message);
            }
        }

        // Then the providers, for the rest.
        var types = candidates.Where(c => !fromSource.Contains(c.Path)).Select(c => ImageTypeOf(c.Entry.Kind)!.Value).Distinct().ToList();
        if (types.Count > 0)
        {
            try
            {
                await _refresher.RefreshImagesAsync(item, types, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Jellysquash: could not download artwork again for {Item}", item.Name);
                if (fromSource.Count == 0)
                {
                    return (0, 0, candidates.Count, 0);
                }
            }
        }

        var current = (_libraryManager.GetItemById(itemId) ?? item).ImageInfos?.Select(i => i.Path).ToHashSet(StringComparer.Ordinal) ?? [];
        int replaced = 0, kept = 0, exact = 0;
        foreach (var c in candidates)
        {
            if (Stamp(c.Path) == before[c.Path] && current.Contains(c.Path))
            {
                // The provider gave back the same file, or nothing: don't offer it again for these limits.
                _shrunk.MarkTried(c.Path, config.GetRule(c.Entry.Kind).BoxWidth);
                kept++;
            }
            else
            {
                _shrunk.Forget(c.Path);
                _activity.Forget(c.Path);
                replaced++;
                exact += fromSource.Contains(c.Path) ? 1 : 0;
            }
        }

        if (replaced > 0)
        {
            OptimiseNewImages(itemId, candidates.Select(c => c.Entry.Kind).ToHashSet(), cancellationToken);
        }

        return (replaced, kept, 0, exact);
    }

    private static int? IndexOf(BaseItem item, ImageType type, string path)
    {
        if (type != ImageType.Backdrop)
        {
            return null;
        }

        var index = item.GetImages(type).Select(i => i.Path).ToList().IndexOf(path);
        return index >= 0 ? index : null;
    }

    private void OptimiseNewImages(Guid itemId, HashSet<ArtworkKind> kinds, CancellationToken cancellationToken)
    {
        // Optimise the new copies now, whether or not automatic optimising is on.
        var item = _libraryManager.GetItemById(itemId);
        if (item is null)
        {
            return;
        }

        foreach (var image in ArtworkEnumerator.ImagesOf(item).Where(i => kinds.Contains(i.Kind)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rule = _optimiser.RuleFor(image.Kind);
            FileResult result;
            try
            {
                result = _optimiser.Optimise(image, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                result = new FileResult(image, FileOutcome.Failed, Error: ex.Message);
            }

            _checked.Record(result, rule.Hash);
            _activity.Record(result, ProcessedBy.Redownload);
            _shrunk.Record(result, rule);
        }
    }

    private static (long Length, DateTime Modified) Stamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? (info.Length, info.LastWriteTimeUtc) : (-1, DateTime.MinValue);
        }
        catch (IOException)
        {
            return (-1, DateTime.MinValue);
        }
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => [];
}
