using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Jellysquash.Sources;

/// <summary>
/// Sits in Jellyfin's HTTP clients and notes the address of every image it downloads.
/// It reads nothing else and changes nothing: the response is buffered so Jellyfin
/// still reads it in full.
/// </summary>
public class DownloadWatcher : DelegatingHandler
{
    /// <summary>Larger responses are not noted.</summary>
    public const long MaxBytes = 64L * 1024 * 1024;

    private readonly RecentDownloads _recent;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="DownloadWatcher"/> class.</summary>
    /// <param name="recent">Where addresses are noted.</param>
    /// <param name="logger">Logger.</param>
    public DownloadWatcher(RecentDownloads recent, ILogger logger)
    {
        _recent = recent;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        try
        {
            if (request.Method == HttpMethod.Get
                && request.RequestUri is { IsAbsoluteUri: true } uri
                && uri.Scheme is "http" or "https"
                && response.IsSuccessStatusCode
                && response.Content.Headers.ContentType?.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true
                && (response.Content.Headers.ContentLength ?? 0) <= MaxBytes)
            {
                await response.Content.LoadIntoBufferAsync(MaxBytes, cancellationToken).ConfigureAwait(false);
                var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                _recent.Add(uri.AbsoluteUri, bytes);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Never break Jellyfin's download.
            _logger.LogDebug(ex, "Jellysquash: could not note the address of {Url}", request.RequestUri);
        }

        return response;
    }
}

/// <summary>Adds <see cref="DownloadWatcher"/> to every HTTP client Jellyfin makes.</summary>
public class DownloadWatcherFilter : IHttpMessageHandlerBuilderFilter
{
    private readonly RecentDownloads _recent;
    private readonly ILogger<DownloadWatcher> _logger;

    /// <summary>Initializes a new instance of the <see cref="DownloadWatcherFilter"/> class.</summary>
    /// <param name="recent">Where addresses are noted.</param>
    /// <param name="logger">Logger.</param>
    public DownloadWatcherFilter(RecentDownloads recent, ILogger<DownloadWatcher> logger)
    {
        _recent = recent;
        _logger = logger;
    }

    /// <inheritdoc />
    public Action<HttpMessageHandlerBuilder> Configure(Action<HttpMessageHandlerBuilder> next)
    {
        ArgumentNullException.ThrowIfNull(next);
        return builder =>
        {
            next(builder);
            builder.AdditionalHandlers.Add(new DownloadWatcher(_recent, _logger));
        };
    }
}
