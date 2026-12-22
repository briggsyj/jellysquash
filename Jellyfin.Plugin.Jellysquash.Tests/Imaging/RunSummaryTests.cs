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
        summary.Add(new FileResult(new ArtworkImage("a", ArtworkKind.PrimaryVideo), FileOutcome.Optimised, OriginalBytes: 3 * 1048576, NewBytes: 1048576));
        summary.Add(new FileResult(new ArtworkImage("b", ArtworkKind.PrimaryVideo), FileOutcome.Optimised, OriginalBytes: 1048576, NewBytes: 524288));
        summary.Add(new FileResult(new ArtworkImage("c", ArtworkKind.PrimaryVideo), FileOutcome.WithinLimits, OriginalBytes: 999));
        summary.Add(new FileResult(new ArtworkImage("d", ArtworkKind.PrimaryVideo), FileOutcome.NotSmaller));
        summary.Add(new FileResult(new ArtworkImage("e", ArtworkKind.PrimaryVideo), FileOutcome.Failed, Error: "x"));

        Assert.Equal(
            "Jellysquash Optimise artwork finished: checked 5, optimised 2, skipped 2, failed 1, 4.0 MB -> 1.5 MB",
            summary.Describe("Optimise artwork", cancelled: false));
        Assert.Contains("cancelled", summary.Describe("Optimise artwork", cancelled: true), System.StringComparison.Ordinal);
    }
}
