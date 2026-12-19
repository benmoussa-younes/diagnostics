// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Diagnostics.Core.Contracts;

public sealed record DiagnosticTargets(
    string DnsHost = "debian.org",
    string HttpsUrl = "https://www.debian.org/")
{
    public static DiagnosticTargets Default { get; } = new();
}
