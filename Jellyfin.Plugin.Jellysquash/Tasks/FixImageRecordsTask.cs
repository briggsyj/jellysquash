using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Jellysquash.Library;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Jellysquash.Tasks;

/// <summary>
/// Runs once after updating to 0.3.2: gives images optimised by earlier versions a new date
/// and their real size in Jellyfin (see <see cref="ImageRecordFixer"/>).
/// </summary>
public class FixImageRecordsTask : IScheduledTask, IConfigurableScheduledTask
{
    /// <summary>The task key.</summary>
    public const string TaskKey = "JellysquashFixImageRecords";

    private readonly ArtworkEnumerator _enumerator;
    private readonly Func<string> _dataFolder;
    private readonly ILogger<FixImageRecordsTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="FixImageRecordsTask"/> class.
    /// </summary>
    /// <param name="enumerator">Library items.</param>
    /// <param name="logger">Logger.</param>
    public FixImageRecordsTask(ArtworkEnumerator enumerator, ILogger<FixImageRecordsTask> logger)
        : this(enumerator, () => Plugin.Instance?.DataFolderPath ?? Path.GetTempPath(), logger)
    {
    }

    internal FixImageRecordsTask(ArtworkEnumerator enumerator, Func<string> dataFolder, ILogger<FixImageRecordsTask> logger)
    {
        _enumerator = enumerator;
        _dataFolder = dataFolder;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Correct optimised image records";

    /// <inheritdoc />
    public string Key => TaskKey;

    /// <inheritdoc />
    public string Description => "Gives artwork optimised by earlier versions its real size and a new date in Jellyfin. Runs once.";

    /// <inheritdoc />
    public string Category => "Jellysquash";

    /// <inheritdoc />
    public bool IsHidden => true;

    /// <inheritdoc />
    public bool IsEnabled => true;

    /// <inheritdoc />
    public bool IsLogged => true;

    /// <summary>Gets a value indicating whether the task has run to the end before.</summary>
    public bool Done => File.Exists(MarkerPath);

    private string MarkerPath => Path.Combine(_dataFolder(), "jellysquash-records-fixed");

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(progress);
        var total = Math.Max(1, _enumerator.CountItems());
        var done = 0;
        var images = 0;
        var items = 0;
        foreach (var item in _enumerator.Items(cancellationToken))
        {
            var count = ImageRecordFixer.Fix(item, DateTime.UtcNow);
            if (count > 0)
            {
                try
                {
                    using (SelfUpdate.Begin())
                    {
                        await item.UpdateToRepositoryAsync(ItemUpdateType.ImageUpdate, cancellationToken).ConfigureAwait(false);
                    }

                    images += count;
                    items++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Jellysquash: could not correct the image records of {Item}", item.Name);
                }
            }

            progress.Report(Math.Min(100d, 100d * ++done / total));
        }

        Directory.CreateDirectory(_dataFolder());
        await File.WriteAllTextAsync(MarkerPath, DateTime.UtcNow.ToString("O"), CancellationToken.None).ConfigureAwait(false);
        _logger.LogInformation("Jellysquash: corrected the size and date of {Images} optimised images on {Items} items", images, items);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => [];
}
