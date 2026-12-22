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
using Jellyfin.Plugin.Jellysquash.Tasks;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Tasks;

public sealed class ArtworkTasksTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly PluginConfiguration _config = new();
    private readonly TestLibrary _library = new();
    private readonly FakeRecords _records = new();
    private readonly ArtworkOptimiser _optimiser;
    private readonly CheckedFiles _checked;
    private readonly ArtworkRunner _runner;
    private readonly ScanReportStore _store;
    private readonly ActivityStore _activity;
    private string _poster = string.Empty;
    private string _logo = string.Empty;
    private string _small = string.Empty;
    private string _corrupt = string.Empty;

    public ArtworkTasksTests()
    {
        Func<string> data = () => Path.Combine(_dir.Path, "data");
        _optimiser = new ArtworkOptimiser(() => _config, _records, NullLogger<ArtworkOptimiser>.Instance);
        _checked = new CheckedFiles(data);
        _runner = new ArtworkRunner(new ArtworkEnumerator(_library.Manager, _library.ChapterManager), _optimiser, _checked);
        _store = new ScanReportStore(data);
        _activity = new ActivityStore(data);
    }

    public void Dispose() => _dir.Dispose();

    private ScanArtworkTask Scan() => new(_runner, _optimiser, _store, _activity, () => _config, NullLogger<ScanArtworkTask>.Instance);

    private OptimiseArtworkTask OptimiseTask() => new(_runner, _optimiser, _store, _activity, () => _config, NullLogger<OptimiseArtworkTask>.Instance);

    private void BuildLibrary()
    {
        var movieDir = Directory.CreateDirectory(Path.Combine(_dir.Path, "Movies", "Ray Gunn (2026)")).FullName;
        _poster = TestImages.Write(movieDir, "folder.jpg", TestImages.Jpeg(2000, 3000, noise: 8));
        _logo = TestImages.Write(movieDir, "logo.png", TestImages.Png(1600, 620, alpha: true, noise: 0));
        _small = TestImages.Write(movieDir, "landscape.jpg", TestImages.Jpeg(1280, 720, quality: 70, noise: 4));
        _corrupt = TestImages.Write(movieDir, "banner.jpg", [1, 2, 3, 4, 5]);
        _library.Items.Add(new Movie
        {
            Id = Guid.NewGuid(),
            Name = "Ray Gunn",
            ImageInfos =
            [
                new ItemImageInfo { Path = _poster, Type = ImageType.Primary },
                new ItemImageInfo { Path = _logo, Type = ImageType.Logo },
                new ItemImageInfo { Path = _small, Type = ImageType.Thumb },
                new ItemImageInfo { Path = _corrupt, Type = ImageType.Banner },
            ],
        });
    }

    private static Dictionary<string, (byte[] Bytes, DateTime Mtime)> Snapshot(string dir) =>
        Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "data" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .ToDictionary(f => f, f => (File.ReadAllBytes(f), File.GetLastWriteTimeUtc(f)));

    [Fact]
    public async Task Scan_reports_images_to_optimise_and_changes_nothing()
    {
        BuildLibrary();
        var before = Snapshot(_dir.Path);
        var progress = new List<double>();

        await Scan().ExecuteAsync(new SyncProgress(progress.Add), CancellationToken.None);

        var after = Snapshot(_dir.Path);
        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        foreach (var (path, state) in before)
        {
            Assert.Equal(state.Bytes, after[path].Bytes);
            Assert.Equal(state.Mtime, after[path].Mtime);
        }

        var report = _store.Load()!;
        Assert.False(report.Cancelled);
        Assert.Equal("Scan artwork", report.Source);
        Assert.Equal((4, 2, 1), (report.Checked, report.ToOptimise, report.Failed));
        Assert.Equal(new FileInfo(_poster).Length + new FileInfo(_logo).Length, report.Bytes);
        Assert.True(report.EstimatedBytes < report.Bytes);
        Assert.Equal(1, report.Kinds[ArtworkKind.PrimaryVideo].Count);
        Assert.Equal(1, report.Kinds[ArtworkKind.Logo].Count);
        Assert.Equal(100, progress[^1]);

        // Failures are listed under Needs attention with their item, but not in Recent activity.
        var activity = _activity.Snapshot();
        var attention = Assert.Single(activity.NeedsAttention.Values);
        Assert.Equal((_corrupt, "Ray Gunn"), (attention.Path, attention.ItemName));
        Assert.Empty(activity.Recent);
    }

    [Fact]
    public async Task Second_scan_skips_unchanged_files_until_settings_change()
    {
        BuildLibrary();
        await Scan().ExecuteAsync(new SyncProgress(_ => { }), CancellationToken.None);

        await Scan().ExecuteAsync(new SyncProgress(_ => { }), CancellationToken.None);
        Assert.Equal(1, _store.Load()!.Unchanged); // the small thumb; the rest need work or failed

        _config.Rules.First(r => r.Kind == ArtworkKind.Thumb).MaxWidth = 640;
        await Scan().ExecuteAsync(new SyncProgress(_ => { }), CancellationToken.None);
        Assert.Equal((0, 3), (_store.Load()!.Unchanged, _store.Load()!.ToOptimise));
    }

    [Fact]
    public void Scan_runs_weekly_on_sunday_at_two_for_four_hours()
    {
        var trigger = Assert.Single(Scan().GetDefaultTriggers());
        Assert.Equal(TaskTriggerInfoType.WeeklyTrigger, trigger.Type);
        Assert.Equal(DayOfWeek.Sunday, trigger.DayOfWeek);
        Assert.Equal(TimeSpan.FromHours(2).Ticks, trigger.TimeOfDayTicks);
        Assert.Equal(TimeSpan.FromHours(4).Ticks, trigger.MaxRuntimeTicks);
        Assert.Empty(OptimiseTask().GetDefaultTriggers());
        Assert.Contains("Changes nothing", Scan().Description, StringComparison.Ordinal);
        Assert.Contains("No scan needed first", OptimiseTask().Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancelled_scan_saves_partial_report()
    {
        BuildLibrary();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Scan().ExecuteAsync(new SyncProgress(_ => { }), cts.Token));

        Assert.True(_store.Load()!.Cancelled);
    }

    [Fact]
    public async Task Optimise_fixes_everything_reports_and_tracks_activity()
    {
        BuildLibrary();
        var smallBytes = File.ReadAllBytes(_small);
        var task = OptimiseTask();

        await task.ExecuteAsync(new SyncProgress(_ => { }), CancellationToken.None);

        var summary = task.LastSummary!;
        Assert.Equal((4, 2, 1, 1), (summary.Checked, summary.Resized, summary.Skipped, summary.Failed));
        Assert.Equal(smallBytes, File.ReadAllBytes(_small));
        using (var codec = TestImages.Open(_poster))
        {
            Assert.Equal(1000, codec.Info.Width);
        }

        // The logo became WebP and Jellyfin was told.
        Assert.False(File.Exists(_logo));
        Assert.Equal(Path.ChangeExtension(_logo, ".webp"), Assert.Single(_records.Updates).NewPath);

        // The last-scan figures now show what is left.
        var report = _store.Load()!;
        Assert.Equal(("Optimise artwork", 0), (report.Source, report.ToOptimise));

        var activity = _activity.Snapshot();
        Assert.Equal(2, activity.ImagesOptimised);
        Assert.True(activity.BytesSaved > 0);
        Assert.Equal(3, activity.Recent.Count); // two optimised, one failed
        Assert.All(activity.Recent.Where(r => r.Error is null), r => Assert.Equal(ProcessedBy.OptimiseTask, r.Source));
        Assert.Equal(_corrupt, Assert.Single(activity.NeedsAttention.Values).Path);
    }

    [Fact]
    public async Task Second_optimise_opens_only_changed_or_failed_files()
    {
        BuildLibrary();
        var task = OptimiseTask();
        await task.ExecuteAsync(new SyncProgress(_ => { }), CancellationToken.None);

        // Jellyfin now points at the WebP logo.
        var item = _library.Items[0];
        item.ImageInfos.First(i => i.Type == ImageType.Logo).Path = Path.ChangeExtension(_logo, ".webp");
        var results = new List<FileResult>();
        await _runner.RunAsync(_optimiser.Optimise, results.Add, 1, new SyncProgress(_ => { }), CancellationToken.None);

        Assert.Equal(3, results.Count(r => r.Outcome == FileOutcome.Unchanged));
        Assert.Equal(_corrupt, Assert.Single(results, r => r.Outcome != FileOutcome.Unchanged).Path);
    }

    [Fact]
    public async Task Runner_turns_unexpected_errors_into_failures()
    {
        BuildLibrary();
        var results = new List<FileResult>();

        await _runner.RunAsync((image, _) => throw new ArgumentException("boom"), results.Add, 1, new SyncProgress(_ => { }), CancellationToken.None);

        Assert.Equal(4, results.Count);
        Assert.All(results, r => Assert.Equal(FileOutcome.Failed, r.Outcome));
    }
}
