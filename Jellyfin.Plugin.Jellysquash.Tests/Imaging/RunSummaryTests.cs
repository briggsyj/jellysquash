using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Rules;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Imaging;

public class RunSummaryTests
{
    [Fact]
    public void Counts_and_sizes()
    {
        var summary = new RunSummary();
        summary.Add(new FileResult("a", ImageCategory.Poster, FileOutcome.Resized, OriginalBytes: 3 * 1048576, NewBytes: 1048576));
        summary.Add(new FileResult("b", ImageCategory.Backdrop, FileOutcome.Recompressed, OriginalBytes: 1048576, NewBytes: 524288));
        summary.Add(new FileResult("c", ImageCategory.Poster, FileOutcome.WithinLimits, OriginalBytes: 999));
        summary.Add(new FileResult("d", ImageCategory.Poster, FileOutcome.NotSmaller));
        summary.Add(new FileResult("e", ImageCategory.Excluded, FileOutcome.Failed, Error: "x"));

        Assert.Equal(
            "Jellysquash Optimise artwork finished: checked 5, resized 2, skipped 2, failed 1, 4.0 MB -> 1.5 MB",
            summary.Describe("Optimise artwork", cancelled: false));
        Assert.Contains("cancelled", summary.Describe("Optimise artwork", cancelled: true), System.StringComparison.Ordinal);
    }
}
