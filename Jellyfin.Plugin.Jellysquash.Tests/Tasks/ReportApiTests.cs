using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Jellyfin.Plugin.Jellysquash.Api;
using Jellyfin.Plugin.Jellysquash.Configuration;
using MediaBrowser.Model.Tasks;
using NSubstitute;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Reporting;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using Microsoft.AspNetCore.Authorization;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Tasks;

public sealed class ReportApiTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private string Data => Path.Combine(_dir.Path, "data");

    private JellysquashController Controller(ScanReportStore store, PluginConfiguration? config = null)
    {
        var tasks = Substitute.For<ITaskManager>();
        tasks.ScheduledTasks.Returns([]);
        config ??= new PluginConfiguration();
        return new JellysquashController(store, new ActivityStore(() => Data), new ShrunkFiles(() => Data), new RedownloadReportStore(() => Data), tasks, new Jellyfin.Plugin.Jellysquash.Library.RedownloadScope(() => "/"), () => config, new UserChoices(() => Data), null!);
    }

    [Fact]
    public void Report_before_any_run_is_empty()
    {
        var report = Controller(new ScanReportStore(() => Data)).GetReport().Value!;
        Assert.Null(report.LastScan);
        Assert.Equal((0L, 0L, 0), (report.ImagesOptimised, report.BytesSaved, report.Failed));
        Assert.Empty(report.Recent);
        Assert.Empty(report.NeedsAttention);
    }

    [Fact]
    public void Report_has_scan_totals_activity_and_attention()
    {
        var store = new ScanReportStore(() => Data);
        var activity = new ActivityStore(() => Data);
        var file = TestImages.Write(_dir.Path, "logo.webp", [1]);
        var id = Guid.NewGuid();
        store.Save(ScanReport.From(
            [new FileResult(new ArtworkImage("/m/folder.jpg", ArtworkKind.PrimaryVideo), FileOutcome.WouldOptimise, 2000, 3000, 1000, 1000, 1500, 250)],
            "Scan artwork",
            cancelled: false,
            new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc)));
        activity.Record(new FileResult(new ArtworkImage(file, ArtworkKind.Logo, id, "Ray Gunn"), FileOutcome.Optimised, 1600, 620, 900_000, 800, 310, 400_000) { OverTarget = true, TargetBytes = 150 * 1024 }, ProcessedBy.Automatic);
        activity.Record(new FileResult(new ArtworkImage("/gone.jpg", ArtworkKind.Banner, id, "Ray Gunn"), FileOutcome.Failed, Error: "File not found"), ProcessedBy.OptimiseTask);
        activity.Flush();

        // A fresh store reads the saved file.
        var report = Controller(store).GetReport().Value!;

        Assert.Equal(1, report.LastScan!.ToOptimise);
        Assert.Equal((1L, 500_000L), (report.ImagesOptimised, report.BytesSaved));
        Assert.Equal(2, report.Recent.Count);
        Assert.Equal(ProcessedBy.OptimiseTask, report.Recent[0].Source);

        // The failed image's file is gone, so it no longer needs attention; the over-target logo does.
        var attention = Assert.Single(report.NeedsAttention);
        Assert.Equal((file, id, "Ray Gunn", (string?)null), (attention.Path, attention.ItemId, attention.ItemName, attention.Error));
        Assert.Equal(0, report.Failed);

        // A later success clears it.
        activity = new ActivityStore(() => Data);
        activity.Record(new FileResult(new ArtworkImage(file, ArtworkKind.Logo, id, "Ray Gunn"), FileOutcome.WithinLimits, OriginalBytes: 100), ProcessedBy.Automatic);
        Assert.Empty(activity.Snapshot().NeedsAttention);
    }

    [Fact]
    public void Recent_activity_keeps_the_last_twenty()
    {
        var activity = new ActivityStore(() => Data);
        for (var i = 0; i < 25; i++)
        {
            activity.Record(new FileResult(new ArtworkImage($"/m/{i}.jpg", ArtworkKind.PrimaryVideo), FileOutcome.Optimised, OriginalBytes: 10, NewBytes: 5), ProcessedBy.OptimiseTask);
        }

        var data = activity.Snapshot();
        Assert.Equal(20, data.Recent.Count);
        Assert.Equal("/m/24.jpg", data.Recent[0].Path);
        Assert.Equal(25, data.ImagesOptimised);
        Assert.Equal(125, data.BytesSaved);
    }

    [Fact]
    public void Info_lists_every_row_with_defaults()
    {
        var info = Controller(new ScanReportStore(() => Data)).GetInfo().Value!;
        Assert.Equal(KindInfo.All.Count, info.Rows.Count);
        Assert.Equal(Math.Max(1, Environment.ProcessorCount / 2), info.AutomaticImagesAtOnce);
        var logo = info.Rows.Single(r => r.Kind == ArtworkKind.Logo);
        Assert.Equal([OutputFormat.Webp, OutputFormat.Png], logo.Formats);
        Assert.Equal((1200, 0, 340), (logo.Defaults.MaxWidth, logo.Defaults.MaxHeight, logo.Defaults.ShrinkOverKb));
        Assert.Equal(["Low-end", "Mobile", "1080p", "1440p", "4K"], info.Presets.Select(p => p.Name));
        Assert.Equal("4K", info.DefaultPreset);
        var json = JsonSerializer.Serialize(info, JsonFile.Options);
        Assert.Contains("\"Webp\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Endpoints_require_admin()
    {
        var attribute = (AuthorizeAttribute)Attribute.GetCustomAttribute(typeof(JellysquashController), typeof(AuthorizeAttribute))!;
        Assert.Equal("RequiresElevation", attribute.Policy);
    }

    [Fact]
    public void Report_is_out_of_date_after_the_limits_change()
    {
        var config = new PluginConfiguration();
        var store = new ScanReportStore(() => Data);
        store.Save(ScanReport.From([], "Scan artwork", false, DateTime.UtcNow) with { SettingsHash = config.SettingsHash() });
        Assert.True(Controller(store, config).GetReport().Value!.ScanUpToDate);
        config.Rules.First(r => r.Kind == ArtworkKind.Backdrop).MaxWidth = 1920;
        Assert.False(Controller(store, config).GetReport().Value!.ScanUpToDate);
    }

    [Fact]
    public void Run_starts_a_task_and_refuses_while_one_runs()
    {
        var scan = Substitute.For<IScheduledTaskWorker>();
        var task = Substitute.For<IScheduledTask>();
        task.Key.Returns(Jellyfin.Plugin.Jellysquash.Tasks.ScanArtworkTask.TaskKey);
        scan.ScheduledTask.Returns(task);
        scan.Name.Returns("Scan artwork");
        scan.State.Returns(TaskState.Idle);
        var tasks = Substitute.For<ITaskManager>();
        tasks.ScheduledTasks.Returns([scan]);
        var config = new PluginConfiguration();
        var controller = new JellysquashController(new ScanReportStore(() => Data), new ActivityStore(() => Data), new ShrunkFiles(() => Data), new RedownloadReportStore(() => Data), tasks, new Jellyfin.Plugin.Jellysquash.Library.RedownloadScope(() => "/"), () => config, new UserChoices(() => Data), null!);

        Assert.IsType<Microsoft.AspNetCore.Mvc.NotFoundResult>(controller.Start("Nope"));
        Assert.IsType<Microsoft.AspNetCore.Mvc.NoContentResult>(controller.Start("scan"));
        tasks.Received(1).QueueScheduledTask(task, Arg.Any<TaskOptions>());

        scan.State.Returns(TaskState.Running);
        scan.CurrentProgress.Returns(42d);
        Assert.IsType<Microsoft.AspNetCore.Mvc.ConflictResult>(controller.Start("Scan"));
        var running = controller.GetReport().Value!.Running!;
        Assert.Equal(("Scan", 42d), (running.Task, running.Progress));
        controller.Stop();
        tasks.Received(1).Cancel(scan);
    }
}

public sealed class LegacyReportTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Report_saved_by_0_1_counts_as_no_scan()
    {
        File.WriteAllText(Path.Combine(_dir.Path, ScanReportStore.FileName), "{\"GeneratedUtc\":\"2026-12-21T19:39:57Z\",\"Checked\":10,\"Oversized\":3,\"Categories\":{\"Poster\":{\"Count\":3}}}");
        var store = new ScanReportStore(() => _dir.Path);
        Assert.Null(store.Load());
        Assert.False(store.Exists);
    }
}

public sealed class LibrarySavingTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Library_saving_counts_each_file_once_against_its_first_original()
    {
        var file = Path.Combine(_dir.Path, "backdrop.jpg");
        File.WriteAllBytes(file, [1]);
        var activity = new ActivityStore(() => _dir.Path);
        var image = new ArtworkImage(file, ArtworkKind.Backdrop);

        // Shrunk at 4K, then again at 1080p: the library saves 1000 - 200, not (1000 - 500) + (500 - 200) twice over.
        activity.Record(new FileResult(image, FileOutcome.Optimised, OriginalBytes: 1000, NewBytes: 500), ProcessedBy.Automatic);
        activity.Record(new FileResult(image, FileOutcome.Optimised, OriginalBytes: 500, NewBytes: 200), ProcessedBy.OptimiseTask);
        var data = activity.Snapshot();
        Assert.Equal((800L, 1L), (data.LibraryBytesSaved, data.LibraryImages));

        // Downloaded again: the old saving goes; the new copy counts against the new download.
        activity.Forget(file);
        activity.Record(new FileResult(image, FileOutcome.Optimised, OriginalBytes: 3000, NewBytes: 900), ProcessedBy.Redownload);
        Assert.Equal(2100L, activity.Snapshot().LibraryBytesSaved);

        // A deleted file no longer counts.
        File.Delete(file);
        Assert.Equal((0L, 0L), (activity.Snapshot().LibraryBytesSaved, activity.Snapshot().LibraryImages));
    }

    [Fact]
    public void Totals_from_0_3_are_kept_as_they_are()
    {
        File.WriteAllText(Path.Combine(_dir.Path, ActivityStore.FileName), "{\"ImagesOptimised\":5,\"BytesSaved\":12345,\"Recent\":[],\"NeedsAttention\":{}}");
        var data = new ActivityStore(() => _dir.Path).Snapshot();
        Assert.Equal((12345L, 5L), (data.LibraryBytesSaved, data.LibraryImages));
    }
}
