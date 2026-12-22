using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Jellysquash.Imaging;
using Jellyfin.Plugin.Jellysquash.Rules;
using Jellyfin.Plugin.Jellysquash.Sources;
using Jellyfin.Plugin.Jellysquash.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.Jellysquash.Tests.Sources;

public sealed class SourcesTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose() => _dir.Dispose();

    private sealed class Reply(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(response);
    }

    private static HttpResponseMessage Image(byte[] bytes, string type = "image/jpeg")
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(type);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    [Fact]
    public async Task Image_downloads_are_noted_and_still_read_in_full()
    {
        var recent = new RecentDownloads();
        var bytes = TestImages.Jpeg(100, 150, noise: 4);
        using var client = new HttpClient(new DownloadWatcher(recent, NullLogger.Instance) { InnerHandler = new Reply(Image(bytes)) });

        var read = await client.GetByteArrayAsync(new Uri("https://image.tmdb.org/t/p/original/a.jpg"));

        Assert.Equal(bytes, read);
        Assert.Equal("https://image.tmdb.org/t/p/original/a.jpg", recent.Find(bytes));
    }

    [Fact]
    public async Task Other_responses_are_ignored()
    {
        var recent = new RecentDownloads();
        using var client = new HttpClient(new DownloadWatcher(recent, NullLogger.Instance) { InnerHandler = new Reply(Image("{}"u8.ToArray(), "application/json")) });

        await client.GetStringAsync(new Uri("https://api.themoviedb.org/3/movie/1"));

        Assert.Equal(0, recent.Count);
    }

    [Fact]
    public void Old_downloads_are_forgotten()
    {
        var now = DateTime.UtcNow;
        var recent = new RecentDownloads(() => now);
        recent.Add("https://x/a.jpg", [1, 2, 3]);
        now += RecentDownloads.MaxAge + TimeSpan.FromMinutes(1);
        Assert.Null(recent.Find([1, 2, 3]));
    }

    [Fact]
    public void An_address_follows_the_file_until_it_is_replaced_by_something_else()
    {
        var path = TestImages.Write(_dir.Path, "backdrop.jpg", TestImages.Jpeg(400, 225, noise: 4));
        var sources = new ArtworkSources(() => _dir.Path);
        var image = new ArtworkImage(path, ArtworkKind.Backdrop, Guid.NewGuid(), "Film");
        var length = new FileInfo(path).Length;
        sources.Record(new FileResult(image, FileOutcome.WithinLimits, 400, 225, length) { SourceUrl = "https://x/b.jpg" });
        sources.Flush();

        // Optimised later, when the download is long forgotten: the address is kept.
        File.WriteAllBytes(path, TestImages.Jpeg(300, 169, noise: 4));
        sources = new ArtworkSources(() => _dir.Path);
        sources.Record(new FileResult(image, FileOutcome.Optimised, 400, 225, length, 300, 169, new FileInfo(path).Length));
        Assert.Equal("https://x/b.jpg", sources.UrlFor(path));

        // Replaced by an upload: no longer trusted.
        File.WriteAllBytes(path, TestImages.Jpeg(500, 281, noise: 4));
        Assert.Null(sources.UrlFor(path));
    }
}
