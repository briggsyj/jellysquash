using System;
using System.IO;

namespace Jellyfin.Plugin.Jellysquash.Reporting;

/// <summary>The result of the last "Download artwork again" run.</summary>
public sealed record RedownloadReport
{
    /// <summary>Gets when the run ended (UTC).</summary>
    public DateTime GeneratedUtc { get; init; }

    /// <summary>Gets a value indicating whether the run was cancelled.</summary>
    public bool Cancelled { get; init; }

    /// <summary>Gets the number of images the run set out to download again.</summary>
    public int Requested { get; init; }

    /// <summary>Gets the number replaced with a new download.</summary>
    public int Replaced { get; init; }

    /// <summary>Gets the number kept because the provider had nothing new.</summary>
    public int Kept { get; init; }

    /// <summary>Gets how many of the replaced images came from the address the original was downloaded from.</summary>
    public int Exact { get; init; }

    /// <summary>Gets the number that failed.</summary>
    public int Failed { get; init; }
}

/// <summary>Saves and loads the last <see cref="RedownloadReport"/>.</summary>
public class RedownloadReportStore
{
    /// <summary>File name of the saved report.</summary>
    public const string FileName = "jellysquash-redownload.json";

    private readonly Func<string> _folder;

    /// <summary>
    /// Initializes a new instance of the <see cref="RedownloadReportStore"/> class.
    /// </summary>
    /// <param name="folder">Returns the folder to keep the report in.</param>
    public RedownloadReportStore(Func<string> folder)
    {
        _folder = folder;
    }

    /// <summary>Saves a report.</summary>
    /// <param name="report">The report.</param>
    public void Save(RedownloadReport report) => JsonFile.Save(Path.Combine(_folder(), FileName), report);

    /// <summary>Loads the last report.</summary>
    /// <returns>The report, or <c>null</c>.</returns>
    public RedownloadReport? Load() => JsonFile.Load<RedownloadReport>(Path.Combine(_folder(), FileName));
}
