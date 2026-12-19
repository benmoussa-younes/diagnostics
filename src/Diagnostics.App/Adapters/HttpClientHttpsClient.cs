// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net;
using Core.Results;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Modules.Network;

namespace Diagnostics.App.Adapters;

internal sealed class HttpClientHttpsClient : IHttpsClient, IDisposable
{
    public const int MaxBodyBytes = 16_384;

    private readonly HttpClient _client;
    private readonly bool _ownsClient;

    public HttpClientHttpsClient()
        : this(CreateClient(), ownsClient: true)
    {
    }

    public HttpClientHttpsClient(HttpClient client)
        : this(client, ownsClient: false)
    {
    }

    private HttpClientHttpsClient(HttpClient client, bool ownsClient)
    {
        ArgumentNullException.ThrowIfNull(client);

        _client = client;
        _ownsClient = ownsClient;
    }

    public async Task<Result<HttpsResponse>> GetAsync(Uri url, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);

        if (!string.Equals(url.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return Result<HttpsResponse>.Failure(new CoreError(
                DiagnosticErrorCodes.HttpsInvalid,
                "The URL must use the HTTPS scheme."));
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, url);

        try
        {
            using var response = await _client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            long bytesRead = 0;
            var truncated = false;

            if (response.Content is { } content)
            {
                var contentLength = content.Headers.ContentLength;
                await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                (bytesRead, truncated) = await CountBoundedAsync(stream, contentLength, cancellationToken).ConfigureAwait(false);
            }

            var contentType = response.Content?.Headers.ContentType?.ToString();

            if (contentType is { Length: > 256 })
            {
                contentType = contentType[..256];
            }

            return Result<HttpsResponse>.Success(new HttpsResponse(
                (int)response.StatusCode,
                contentType,
                bytesRead,
                truncated));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return Result<HttpsResponse>.Failure(new CoreError(
                DiagnosticErrorCodes.ToolTimeout,
                "The HTTPS request exceeded its internal delay."));
        }
        catch (HttpRequestException)
        {
            return Result<HttpsResponse>.Failure(new CoreError(
                DiagnosticErrorCodes.HttpsRequestFailed,
                "The HTTPS request failed (connection or TLS validation)."));
        }
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _client.Dispose();
        }
    }

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = TimeSpan.FromSeconds(5),
        };
        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    private static async Task<(long BytesRead, bool Truncated)> CountBoundedAsync(
        Stream stream,
        long? contentLength,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[4_096];
        long total = 0;

        while (total < MaxBodyBytes)
        {
            var remaining = (int)Math.Min(buffer.Length, MaxBodyBytes - total);
            var read = await stream
                .ReadAsync(buffer.AsMemory(0, remaining), cancellationToken)
                .ConfigureAwait(false);

            if (read == 0)
            {
                return (total, false);
            }

            total += read;
        }

        var truncated = contentLength is null || contentLength > MaxBodyBytes;
        return (total, truncated);
    }
}
