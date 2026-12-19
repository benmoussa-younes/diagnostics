// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Diagnostics.IntegrationTests.Support;

internal sealed class LocalHttpsServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly X509Certificate2 _certificate;
    private readonly Task _loop;
    private readonly int _statusCode;
    private readonly string _contentType;
    private readonly string _body;

    public LocalHttpsServer(int statusCode = 200, string body = "ok", string contentType = "text/plain")
    {
        _statusCode = statusCode;
        _body = body;
        _contentType = contentType;
        _certificate = CreateCertificate();
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        var endpoint = (IPEndPoint)_listener.LocalEndpoint;
        Port = endpoint.Port;
        _loop = AcceptLoopAsync();
    }

    public int Port { get; }

    public Uri BaseUri => new($"https://127.0.0.1:{Port}/");

    public async ValueTask DisposeAsync()
    {
        _cancellation.Cancel();
        _listener.Stop();

        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (SocketException)
        {
        }

        _certificate.Dispose();
        _cancellation.Dispose();
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cancellation.IsCancellationRequested)
        {
            TcpClient client;

            try
            {
                client = await _listener.AcceptTcpClientAsync(_cancellation.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (SocketException)
            {
                return;
            }

            _ = HandleAsync(client);
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using (client)
        await using (var ssl = new SslStream(client.GetStream(), leaveInnerStreamOpen: false))
        {
            try
            {
                await ssl.AuthenticateAsServerAsync(
                    new SslServerAuthenticationOptions
                    {
                        ServerCertificate = _certificate,
                        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                    },
                    _cancellation.Token).ConfigureAwait(false);
                await ReadHeadersAsync(ssl, _cancellation.Token).ConfigureAwait(false);
                var bodyBytes = Encoding.UTF8.GetBytes(_body);
                var header = string.Concat(
                    "HTTP/1.1 ", _statusCode.ToString(System.Globalization.CultureInfo.InvariantCulture), " ",
                    _statusCode == 302 ? "Found" : "OK", "\r\n",
                    "Content-Type: ", _contentType, "\r\n",
                    "Content-Length: ", bodyBytes.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), "\r\n",
                    "Connection: close\r\n\r\n");
                await ssl.WriteAsync(Encoding.UTF8.GetBytes(header), _cancellation.Token).ConfigureAwait(false);
                await ssl.WriteAsync(bodyBytes, _cancellation.Token).ConfigureAwait(false);
                await ssl.FlushAsync(_cancellation.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (
                exception is IOException or AuthenticationException or OperationCanceledException or SocketException)
            {
            }
        }
    }

    private static async Task ReadHeadersAsync(Stream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[1];
        var tail = new char[4];
        var seen = 0;
        var total = 0;

        while (total < 32_768)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);

            if (read == 0)
            {
                return;
            }

            var character = (char)buffer[0];
            tail[seen % 4] = character;
            seen++;
            total++;

            if (seen >= 4)
            {
                var first = tail[seen % 4];
                var second = tail[(seen + 1) % 4];
                var third = tail[(seen + 2) % 4];
                var fourth = tail[(seen + 3) % 4];

                if (first == '\r' && second == '\n' && third == '\r' && fourth == '\n')
                {
                    return;
                }
            }
        }
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var rsa = RSA.Create(2_048);
        var request = new CertificateRequest(
            "CN=localhost",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        san.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(san.Build());
        return request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(1));
    }
}
