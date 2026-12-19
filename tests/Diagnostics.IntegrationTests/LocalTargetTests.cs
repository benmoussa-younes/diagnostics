// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using Diagnostics.App.Adapters;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Modules.Network;
using Diagnostics.IntegrationTests.Support;

namespace Diagnostics.IntegrationTests;

public sealed class LocalTargetTests
{
    [Fact]
    public async Task The_system_dns_resolver_resolves_localhost_to_a_loopback_address()
    {
        var resolver = new SystemDnsResolver();

        var result = await resolver.ResolveAsync("localhost", CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.Error.Message);
        Assert.NotEmpty(result.Value.Addresses);
        Assert.Contains(result.Value.Addresses, address =>
            IPAddress.TryParse(address, out var parsed) && IPAddress.IsLoopback(parsed));
    }

    [Fact]
    public async Task The_https_probe_succeeds_against_a_controlled_local_tls_target()
    {
        await using var server = new LocalHttpsServer(statusCode: 200, body: "local-ok");
        using var httpClient = TrustingClient();
        using var client = new HttpClientHttpsClient(httpClient);
        var probe = new HttpsProbe(client);

        var outcome = await probe.ExecuteAsync(
            new ProbeContext(new DiagnosticTargets("localhost", server.BaseUri.AbsoluteUri)),
            CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Success, outcome.Status);
        Assert.Equal("200", outcome.Measurement.Metrics.Single(metric => metric.Name == "HTTP status").Value);
        Assert.Equal("8", outcome.Measurement.Metrics.Single(metric => metric.Name == "Body bytes read").Value);
        Assert.Equal("no", outcome.Measurement.Metrics.Single(metric => metric.Name == "Body truncated").Value);
    }

    [Fact]
    public async Task A_redirect_from_the_local_tls_target_is_a_warning()
    {
        await using var server = new LocalHttpsServer(statusCode: 302, body: string.Empty);
        using var httpClient = TrustingClient();
        using var client = new HttpClientHttpsClient(httpClient);
        var probe = new HttpsProbe(client);

        var outcome = await probe.ExecuteAsync(
            new ProbeContext(new DiagnosticTargets("localhost", server.BaseUri.AbsoluteUri)),
            CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Warning, outcome.Status);
    }

    [Fact]
    public async Task A_large_local_body_is_read_only_up_to_the_bound()
    {
        await using var server = new LocalHttpsServer(statusCode: 200, body: new string('a', 30_000));
        using var httpClient = TrustingClient();
        using var client = new HttpClientHttpsClient(httpClient);
        var probe = new HttpsProbe(client);

        var outcome = await probe.ExecuteAsync(
            new ProbeContext(new DiagnosticTargets("localhost", server.BaseUri.AbsoluteUri)),
            CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Success, outcome.Status);
        Assert.Equal("16384", outcome.Measurement.Metrics.Single(metric => metric.Name == "Body bytes read").Value);
        Assert.Equal("yes", outcome.Measurement.Metrics.Single(metric => metric.Name == "Body truncated").Value);
    }

    [Fact]
    public async Task The_https_client_reads_at_most_the_configured_body_bound()
    {
        var oversized = new CountingStream(new byte[30_000]);
        using var oversizedHttpClient = new HttpClient(new StubHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(oversized),
        }))
        { Timeout = Timeout.InfiniteTimeSpan };
        using var oversizedClient = new HttpClientHttpsClient(oversizedHttpClient);

        var truncatedResult = await oversizedClient.GetAsync(new Uri("https://localhost/"), CancellationToken.None);

        Assert.True(truncatedResult.IsSuccess);
        Assert.Equal(16_384, truncatedResult.Value.BodyBytesRead);
        Assert.True(truncatedResult.Value.BodyTruncated);
        Assert.Equal(16_384, oversized.BytesRead);

        var exact = new CountingStream(new byte[16_384]);
        using var exactHttpClient = new HttpClient(new StubHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(exact),
        }))
        { Timeout = Timeout.InfiniteTimeSpan };
        using var exactClient = new HttpClientHttpsClient(exactHttpClient);

        var exactResult = await exactClient.GetAsync(new Uri("https://localhost/"), CancellationToken.None);

        Assert.True(exactResult.IsSuccess);
        Assert.Equal(16_384, exactResult.Value.BodyBytesRead);
        Assert.False(exactResult.Value.BodyTruncated);
        Assert.Equal(16_384, exact.BytesRead);
    }

    [Fact]
    public async Task The_default_https_client_rejects_an_unsigned_local_certificate()
    {
        await using var server = new LocalHttpsServer();
        using var client = new HttpClientHttpsClient();
        var probe = new HttpsProbe(client);

        var outcome = await probe.ExecuteAsync(
            new ProbeContext(new DiagnosticTargets("localhost", server.BaseUri.AbsoluteUri)),
            CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Failure, outcome.Status);
        Assert.Equal(DiagnosticErrorCodes.HttpsRequestFailed, outcome.ErrorCode);
    }

    [Fact]
    public async Task A_closed_local_port_is_an_explicit_https_failure()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        using var httpClient = TrustingClient();
        using var client = new HttpClientHttpsClient(httpClient);
        var probe = new HttpsProbe(client);

        var outcome = await probe.ExecuteAsync(
            new ProbeContext(new DiagnosticTargets("localhost", $"https://127.0.0.1:{port}/")),
            CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Failure, outcome.Status);
        Assert.Equal(DiagnosticErrorCodes.HttpsRequestFailed, outcome.ErrorCode);
    }

    private static HttpClient TrustingClient()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            SslOptions = new SslClientAuthenticationOptions
            {
                RemoteCertificateValidationCallback = (_, _, _, _) => true,
            },
        };
        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    private sealed class StubHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(response);
    }

    private sealed class CountingStream(byte[] buffer) : Stream
    {
        private readonly MemoryStream _inner = new(buffer, writable: false);

        public long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = _inner.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            var read = _inner.Read(buffer);
            BytesRead += read;
            return read;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = _inner.Read(buffer.Span);
            BytesRead += read;
            return ValueTask.FromResult(read);
        }

        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
