using System.Globalization;
using System.Threading;

namespace Jellyfin.Plugin.Jellysquash.Imaging;

/// <summary>
/// Thread-safe totals for one run: checked / resized / skipped / failed and MB before -> after.
/// </summary>
public sealed class RunSummary
{
    private int _checked;
    private int _resized;
    private int _skipped;
    private int _failed;
    private long _bytesBefore;
    private long _bytesAfter;

    /// <summary>Gets the number of images checked.</summary>
    public int Checked => _checked;

    /// <summary>Gets the number of images replaced (resized or re-compressed).</summary>
    public int Resized => _resized;

    /// <summary>Gets the number of images left unchanged.</summary>
    public int Skipped => _skipped;

    /// <summary>Gets the number of images that failed.</summary>
    public int Failed => _failed;

    /// <summary>Gets the total size of the replaced images before optimising.</summary>
    public long BytesBefore => Interlocked.Read(ref _bytesBefore);

    /// <summary>Gets the total size of the replaced images after optimising.</summary>
    public long BytesAfter => Interlocked.Read(ref _bytesAfter);

    /// <summary>Adds one image's result.</summary>
    /// <param name="result">The result.</param>
    public void Add(FileResult result)
    {
        System.ArgumentNullException.ThrowIfNull(result);
        Interlocked.Increment(ref _checked);
        if (result.IsFailure)
        {
            Interlocked.Increment(ref _failed);
        }
        else if (result.Replaced)
        {
            Interlocked.Increment(ref _resized);
            Interlocked.Add(ref _bytesBefore, result.OriginalBytes);
            Interlocked.Add(ref _bytesAfter, result.NewBytes);
        }
        else
        {
            Interlocked.Increment(ref _skipped);
        }
    }

    /// <summary>The info-level summary line.</summary>
    /// <param name="runName">Name of the run, e.g. "Optimise artwork".</param>
    /// <param name="cancelled">Whether the run was cancelled.</param>
    /// <returns>One line of text.</returns>
    public string Describe(string runName, bool cancelled)
    {
        return string.Format(
            CultureInfo.InvariantCulture,
            "Jellysquash {0} {1}: checked {2}, resized {3}, skipped {4}, failed {5}, {6:0.0} MB -> {7:0.0} MB",
            runName,
            cancelled ? "cancelled" : "finished",
            Checked,
            Resized,
            Skipped,
            Failed,
            BytesBefore / 1048576d,
            BytesAfter / 1048576d);
    }
}
