// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Diagnostics.Core.Contracts;

public sealed record ProbeResult(
    string ResultVersion,
    string ProbeId,
    DiagnosticStatus Status,
    string Target,
    long DurationMilliseconds,
    ProbeMeasurement Measurement,
    IReadOnlyList<EvidenceItem> Evidence,
    string Interpretation,
    IReadOnlyList<string> Limits,
    string? ErrorCode = null)
{
    public const string CurrentResultVersion = "0.1.0";
}

public sealed record ProbeOutcome(
    DiagnosticStatus Status,
    string Target,
    ProbeMeasurement Measurement,
    IReadOnlyList<EvidenceItem> Evidence,
    string Interpretation,
    IReadOnlyList<string> Limits,
    string? ErrorCode = null);
