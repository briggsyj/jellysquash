using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Rules;

namespace Jellyfin.Plugin.Jellysquash.Tasks;

/// <summary>Totals for one category in a scan.</summary>
/// <param name="Count">Oversized images.</param>
/// <param name="Bytes">Their size now.</param>
/// <param name="EstimatedBytes">Their estimated size after optimising.</param>
public sealed record CategoryTotals(int Count, long Bytes, long EstimatedBytes);

/// <summary>One oversized image in a scan report.</summary>
/// <param name="Path">File path.</param>
/// <param name="Category">Category.</param>
/// <param name="Width">Width now.</param>
/// <param name="Height">Height now.</param>
/// <param name="Bytes">Size now.</param>
/// <param name="TargetWidth">Target width.</param>
/// <param name="TargetHeight">Target height.</param>
/// <param name="EstimatedBytes">Estimated size after.</param>
public sealed record ScanEntry(string Path, ImageCategory Category, int Width, int Height, long Bytes, int TargetWidth, int TargetHeight, long EstimatedBytes);

/// <summary>
/// The result of a scan (spec artwork-scan, design D10).
/// </summary>
public sealed record ScanReport
{
    /// <summary>Most images listed individually.</summary>
    public const int MaxEntries = 2000;

    /// <summary>Gets when the scan ended (UTC).</summary>
    public DateTime GeneratedUtc { get; init; }

    /// <summary>Gets a value indicating whether the scan was cancelled (report is partial).</summary>
    public bool Cancelled { get; init; }

    /// <summary>Gets the number of images checked.</summary>
    public int Checked { get; init; }

    /// <summary>Gets the number of images over the limits.</summary>
    public int Oversized { get; init; }

    /// <summary>Gets the number of images that could not be read.</summary>
    public int Failed { get; init; }

    /// <summary>Gets the total size of oversized images now.</summary>
    public long Bytes { get; init; }

    /// <summary>Gets the estimated total size of oversized images after optimising.</summary>
    public long EstimatedBytes { get; init; }

    /// <summary>Gets totals per category.</summary>
    public Dictionary<ImageCategory, CategoryTotals> Categories { get; init; } = [];

    /// <summary>Gets the oversized images, largest first, capped at <see cref="MaxEntries"/>.</summary>
    public List<ScanEntry> Entries { get; init; } = [];

    /// <summary>Builds a report from scan results.</summary>
    /// <param name="results">Results of <see cref="ArtworkOptimiser.Examine"/>.</param>
    /// <param name="cancelled">Whether the scan was cancelled.</param>
    /// <param name="nowUtc">Report time.</param>
    /// <returns>The report.</returns>
    public static ScanReport From(IReadOnlyCollection<FileResult> results, bool cancelled, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(results);
        var oversized = results.Where(r => r.Outcome == FileOutcome.WouldResize).ToList();
        return new ScanReport
        {
            GeneratedUtc = nowUtc,
            Cancelled = cancelled,
            Checked = results.Count,
            Oversized = oversized.Count,
            Failed = results.Count(r => r.IsFailure),
            Bytes = oversized.Sum(r => r.OriginalBytes),
            EstimatedBytes = oversized.Sum(r => r.NewBytes),
            Categories = oversized
                .GroupBy(r => r.Category)
                .ToDictionary(g => g.Key, g => new CategoryTotals(g.Count(), g.Sum(r => r.OriginalBytes), g.Sum(r => r.NewBytes))),
            Entries = oversized
                .OrderByDescending(r => r.OriginalBytes)
                .ThenBy(r => r.Path, StringComparer.Ordinal)
                .Take(MaxEntries)
                .Select(r => new ScanEntry(r.Path, r.Category, r.Width, r.Height, r.OriginalBytes, r.NewWidth, r.NewHeight, r.NewBytes))
                .ToList(),
        };
    }

    /// <summary>One info-level summary line.</summary>
    /// <returns>Text.</returns>
    public string Describe() => FormattableString.Invariant(
        $"Jellysquash scan {(Cancelled ? "cancelled" : "finished")}: checked {Checked}, oversized {Oversized}, failed {Failed}, {Bytes / 1048576d:0.0} MB -> about {EstimatedBytes / 1048576d:0.0} MB");
}

/// <summary>
/// Saves and loads the latest scan report as JSON in the plugin's data folder.
/// </summary>
public class ScanReportStore
{
    /// <summary>File name of the saved report.</summary>
    public const string FileName = "jellysquash-scan.json";

    private static readonly JsonSerializerOptions _json = new() { Converters = { new JsonStringEnumConverter() } };
    private readonly Func<string> _folder;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScanReportStore"/> class.
    /// </summary>
    /// <param name="folder">Returns the folder to keep the report in.</param>
    public ScanReportStore(Func<string> folder)
    {
        _folder = folder;
    }

    /// <summary>Saves a report, replacing the previous one.</summary>
    /// <param name="report">The report.</param>
    public void Save(ScanReport report)
    {
        var folder = _folder();
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, FileName);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(report, _json));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Loads the latest report as its saved JSON (PascalCase, enums as names).</summary>
    /// <returns>The JSON, or <c>null</c> if no scan has run.</returns>
    public string? LoadJson()
    {
        var path = Path.Combine(_folder(), FileName);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    /// <summary>Loads the latest report.</summary>
    /// <returns>The report, or <c>null</c> if no scan has run or the file is unreadable.</returns>
    public ScanReport? Load()
    {
        var json = LoadJson();
        if (json is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ScanReport>(json, _json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
