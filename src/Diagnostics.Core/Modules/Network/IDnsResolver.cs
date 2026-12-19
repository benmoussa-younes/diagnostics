// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;

namespace Diagnostics.Core.Modules.Network;

public sealed record DnsResolution(IReadOnlyList<string> Addresses);

public interface IDnsResolver
{
    Task<Result<DnsResolution>> ResolveAsync(string host, CancellationToken cancellationToken);
}
