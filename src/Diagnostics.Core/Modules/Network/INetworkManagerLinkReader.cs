// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;

namespace Diagnostics.Core.Modules.Network;

public enum LinkState
{
    Connected,
    Connecting,
    Disconnected,
    Unavailable,
}

public sealed record LinkObservation(
    LinkState State,
    string? InterfaceName,
    string? InterfaceType,
    string? ConnectionName,
    string? Ssid,
    string? MacAddress,
    IReadOnlyList<string> DnsServers,
    string? Note = null);

public interface INetworkManagerLinkReader
{
    Task<Result<LinkObservation>> ReadAsync(CancellationToken cancellationToken);
}
