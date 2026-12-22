using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Rules;

namespace Jellyfin.Plugin.Jellysquash.Reporting;

/// <summary>Totals for one row in a scan.</summary>
/// <param name="Count">Images to optimise.</param>
/// <param name="Bytes">Their size now.</param>
/// <param name="EstimatedBytes">Their estimated size after optimising.</param>
public sealed record KindTotals(int Count, long Bytes, long EstimatedBytes);

/// <summary>One image to optimise in a scan report.</summary>
/// <param name="Path">File path.</param>
/// <param name="Kind">Row.</param>
/// <param name="Width">Width now.</param>
/// <param name="Height">Height now.</param>
/// <param name="Bytes">Size now.</param>
/// <param name="TargetWidth">Target width.</param>
/// <param name="TargetHeight">Target height.</param>
/// <param name="EstimatedBytes">Estimated size after.</param>
/// <param name="Format">Target format.</param>
public sealed record ScanEntry(string Path, ArtworkKind Kind, int Width, int Height, long Bytes, int TargetWidth, int TargetHeight, long EstimatedBytes, OutputFormat? Format);

/// <summary>
/// The result of the last scan, or of the last "Optimise artwork" run (spec artwork-scan).
/// </summary>
public sealed record ScanReport
{
    /// <summary>Most images listed individually.</summary>
    public const int MaxEntries = 500;

    /// <summary>Gets when the run ended (UTC).</summary>
    public DateTime GeneratedUtc { get; init; }

    /// <summary>Gets the task that made the report: "Scan artwork" or "Optimise artwork".</summary>
    public string Source { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the run was cancelled (report is partial).</summary>
    public bool Cancelled { get; init; }

    /// <summary>Gets the number of images checked, including unchanged ones.</summary>
    public int Checked { get; init; }

    /// <summary>Gets the number of images skipped because they are unchanged since last checked.</summary>
    public int Unchanged { get; init; }

    /// <summary>Gets the number of images to optimise.</summary>
    public int ToOptimise { get; init; }

    /// <summary>Gets the number of images that could not be read.</summary>
    public int Failed { get; init; }

    /// <summary>Gets the total size of the images to optimise now.</summary>
    public long Bytes { get; init; }

    /// <summary>Gets the estimated total size of those images after optimising.</summary>
    public long EstimatedBytes { get; init; }

    /// <summary>Gets the settings the report was made with, to tell when it is out of date.</summary>
    public string SettingsHash { get; init; } = string.Empty;

    /// <summary>Gets totals per row.</summary>
    public Dictionary<ArtworkKind, KindTotals> Kinds { get; init; } = [];

    /// <summary>Gets the images to optimise, largest first, capped at <see cref="MaxEntries"/>.</summary>
    public List<ScanEntry> Entries { get; init; } = [];

    /// <summary>Builds a report from results.</summary>
    /// <param name="results">Results of a run.</param>
    /// <param name="source">Task name.</param>
    /// <param name="cancelled">Whether the run was cancelled.</param>
    /// <param name="nowUtc">Report time.</param>
    /// <returns>The report.</returns>
    public static ScanReport From(IReadOnlyCollection<FileResult> results, string source, bool cancelled, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(results);
        var todo = results.Where(r => r.Outcome == FileOutcome.WouldOptimise).ToList();
        return new ScanReport
        {
            GeneratedUtc = nowUtc,
            Source = source,
            Cancelled = cancelled,
            Checked = results.Count,
            Unchanged = results.Count(r => r.Outcome == FileOutcome.Unchanged),
            ToOptimise = todo.Count,
            Failed = results.Count(r => r.IsFailure),
            Bytes = todo.Sum(r => r.OriginalBytes),
            EstimatedBytes = todo.Sum(r => r.NewBytes),
            Kinds = todo
                .GroupBy(r => r.Kind)
                .ToDictionary(g => g.Key, g => new KindTotals(g.Count(), g.Sum(r => r.OriginalBytes), g.Sum(r => r.NewBytes))),
            Entries = todo
                .OrderByDescending(r => r.OriginalBytes)
                .ThenBy(r => r.Path, StringComparer.Ordinal)
                .Take(MaxEntries)
                .Select(r => new ScanEntry(r.Path, r.Kind, r.Width, r.Height, r.OriginalBytes, r.NewWidth, r.NewHeight, r.NewBytes, r.NewFormat))
                .ToList(),
        };
    }

    /// <summary>One info-level summary line.</summary>
    /// <returns>Text.</returns>
    public string Describe() => FormattableString.Invariant(
        $"Jellysquash {Source} {(Cancelled ? "cancelled" : "finished")}: checked {Checked} ({Unchanged} unchanged), to optimise {ToOptimise}, failed {Failed}, {Bytes / 1048576d:0.0} MB -> about {EstimatedBytes / 1048576d:0.0} MB");
}

/// <summary>
/// Saves and loads the latest report as JSON in the plugin's data folder.
/// </summary>
public class ScanReportStore
{
    /// <summary>File name of the saved report.</summary>
    public const string FileName = "jellysquash-scan.json";

    private readonly Func<string> _folder;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScanReportStore"/> class.
    /// </summary>
    /// <param name="folder">Returns the folder to keep the report in.</param>
    public ScanReportStore(Func<string> folder)
    {
        _folder = folder;
    }

    /// <summary>Gets a value indicating whether a usable report exists (a 0.1 report does not count).</summary>
    public bool Exists => Load() is not null;

    /// <summary>Saves a report, replacing the previous one.</summary>
    /// <param name="report">The report.</param>
    public void Save(ScanReport report) => JsonFile.Save(Path.Combine(_folder(), FileName), report);

    /// <summary>Loads the latest report.</summary>
    /// <returns>The report, or <c>null</c> if none has been made, the file is unreadable, or it was saved by 0.1.</returns>
    public ScanReport? Load()
    {
        var report = JsonFile.Load<ScanReport>(Path.Combine(_folder(), FileName));

        // 0.1 reports have no Source and count differently: treat them as no scan, so a new one runs.
        return string.IsNullOrEmpty(report?.Source) ? null : report;
    }
}
