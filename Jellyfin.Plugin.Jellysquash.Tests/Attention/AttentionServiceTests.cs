using System;
using System.IO;
using System.Linq;
using System.Threading;
using Jellyfin.Plugin.Jellysquash.Attention;
using Jellyfin.Plugin.Jellysquash.Configuration;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Reporting;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Attention;

public sealed class AttentionServiceTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly PluginConfiguration _config = new();
    private readonly FakeRecords _records = new();
    private readonly ActivityStore _activity;
    private readonly CheckedFiles _checked;
    private readonly ShrunkFiles _shrunk;
    private readonly UserChoices _choices;
    private readonly ArtworkOptimiser _optimiser;
    private readonly AttentionService _service;
    private readonly Guid _item = Guid.NewGuid();

    public AttentionServiceTests()
    {
        _config.Rules.Single(r => r.Kind == ArtworkKind.PrimaryPerson).ShrinkOverKb = 20;
        string Data() => Path.Combine(_dir.Path, "data");
        Directory.CreateDirectory(Data());
        _activity = new ActivityStore(Data);
        _checked = new CheckedFiles(Data);
        _shrunk = new ShrunkFiles(Data);
        _choices = new UserChoices(Data);
        _optimiser = new ArtworkOptimiser(() => _config, _records, NullLogger<ArtworkOptimiser>.Instance, choices: _choices);
        var locator = Substitute.For<IArtworkLocator>();
        locator.Locate(Arg.Any<AttentionEntry>()).Returns(c => new ArtworkImage(c.Arg<AttentionEntry>().Path, c.Arg<AttentionEntry>().Kind, _item, "Glen"));
        _service = new AttentionService(_optimiser, _activity, _checked, _shrunk, _choices, locator);
    }

    public void Dispose() => _dir.Dispose();

    // A noisy person photo that stays over its limit at the smallest size the rules allow (20 KB limit).
    private (string Path, ArtworkImage Image) Stubborn()
    {
        var path = TestImages.Write(_dir.Path, "folder.jpg", TestImages.Jpeg(600, 900, noise: 64));
        var image = new ArtworkImage(path, ArtworkKind.PrimaryPerson, _item, "Glen");
        var result = _optimiser.Optimise(image, CancellationToken.None);
        Assert.True(result.OverTarget);
        _activity.Record(result, ProcessedBy.OptimiseTask);
        return (result.CurrentPath, image);
    }

    [Fact]
    public void Preview_over_the_limit_has_no_picture_and_cannot_be_saved()
    {
        var (path, _) = Stubborn();
        var before = File.ReadAllBytes(path);

        var preview = _service.Preview(path, 600, 100);

        Assert.False(preview.Met);
        Assert.Null(preview.Picture);
        Assert.Throws<AttentionException>(() => _service.Save(path, 600, 100, preview.Stamp, CancellationToken.None));
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void Approved_preview_is_saved_exactly_and_leaves_the_list()
    {
        var (path, _) = Stubborn();
        var current = _service.Current(path);
        var before = File.ReadAllBytes(path);

        var preview = _service.Preview(path, 200, 50);

        Assert.True(preview.Met);
        Assert.Equal((200, 300), (preview.Width, preview.Height));
        Assert.Equal(before, File.ReadAllBytes(path)); // nothing saved yet

        _service.Save(path, 200, 50, preview.Stamp, CancellationToken.None);

        Assert.Equal(Convert.FromBase64String(preview.Picture!.Split(',')[1]), File.ReadAllBytes(path));
        Assert.Empty(_activity.Snapshot().NeedsAttention);
        Assert.Equal(ProcessedBy.Manual, _activity.Snapshot().Recent[0].Source);
        Assert.True(_choices.IsDecided(path));
        Assert.False(_choices.IsIgnored(path));
        Assert.True(current.SuggestedWidth < current.Width);
        Assert.StartsWith("data:image/jpeg;base64,", current.Picture, StringComparison.Ordinal);
    }

    [Fact]
    public void Save_is_refused_when_the_picture_changed_after_the_preview()
    {
        var (path, _) = Stubborn();
        var preview = _service.Preview(path, 200, 50);
        var other = TestImages.Jpeg(600, 900, seed: 7, noise: 64);
        File.WriteAllBytes(path, other);

        Assert.Throws<AttentionException>(() => _service.Save(path, 200, 50, preview.Stamp, CancellationToken.None));
        Assert.Equal(other, File.ReadAllBytes(path));
    }

    [Fact]
    public void Ignored_picture_is_left_alone_until_it_changes()
    {
        var (path, image) = Stubborn();

        _service.Ignore(path);

        Assert.Empty(_activity.Snapshot().NeedsAttention);
        Assert.Single(_choices.Ignored());
        Assert.Equal(FileOutcome.Excluded, _optimiser.Optimise(image with { Path = path }, CancellationToken.None).Outcome);
        Assert.Equal(FileOutcome.Excluded, _optimiser.Examine(image with { Path = path }).Outcome);

        File.WriteAllBytes(path, TestImages.Jpeg(300, 450));

        Assert.False(_choices.IsIgnored(path));
        Assert.Empty(_choices.Ignored());
    }

    [Fact]
    public void Stop_ignoring_lists_it_again()
    {
        var (path, _) = Stubborn();
        _service.Ignore(path);

        _service.Restore(path);

        Assert.Single(_activity.Snapshot().NeedsAttention);
        Assert.Empty(_choices.Ignored());
    }

    [Fact]
    public void Files_not_on_the_list_cannot_be_touched()
    {
        var path = TestImages.Write(_dir.Path, "secret.jpg", TestImages.Jpeg(100, 100));

        Assert.Throws<AttentionException>(() => _service.Current(path));
        Assert.Throws<AttentionException>(() => _service.Preview(path, 50, 50));
        Assert.Throws<AttentionException>(() => _service.Ignore(path));
    }
}
