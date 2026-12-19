// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net;
using System.Net.Sockets;
using Core.Results;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Modules.Network;

namespace Diagnostics.App.Adapters;

internal sealed class SystemDnsResolver : IDnsResolver
{
    public async Task<Result<DnsResolution>> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken).ConfigureAwait(false);
            var values = addresses
                .Select(static address => address.ToString())
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            return Result<DnsResolution>.Success(new DnsResolution(values));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (SocketException exception)
        {
            var code = exception.SocketErrorCode == SocketError.HostNotFound ||
                exception.SocketErrorCode == SocketError.NoData ||
                exception.SocketErrorCode == SocketError.TryAgain
                    ? DiagnosticErrorCodes.DnsNotFound
                    : DiagnosticErrorCodes.DnsUnavailable;
            return Result<DnsResolution>.Failure(new CoreError(
                code,
                code == DiagnosticErrorCodes.DnsNotFound
                    ? "The system resolver did not resolve the name."
                    : "The system resolver is unavailable."));
        }
        catch (ArgumentException)
        {
            return Result<DnsResolution>.Failure(new CoreError(
                DiagnosticErrorCodes.DnsInvalid,
                "The supplied DNS name is invalid."));
        }
    }
}
