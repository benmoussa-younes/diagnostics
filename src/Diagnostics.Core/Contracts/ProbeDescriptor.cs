// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Diagnostics.Core.Contracts;

public sealed record ProbeDescriptor(
    string Id,
    string Version,
    string Title,
    string Description,
    IReadOnlyList<string> Dependencies,
    TimeSpan Timeout,
    bool Essential = true,
    string ResultVersion = ProbeResult.CurrentResultVersion);
