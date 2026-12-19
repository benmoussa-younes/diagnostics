// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Diagnostics.Core.Contracts;

public sealed record DiagnosticRunRequest(string ModuleId, DiagnosticTargets Targets);

public sealed record ProbeRunResult(ProbeDescriptor Descriptor, ProbeResult Result);

public sealed record DiagnosticStatusCounts(
    int Success,
    int Failure,
    int Warning,
    int Indeterminate,
    int NotTested)
{
    public static DiagnosticStatusCounts Empty { get; } = new(0, 0, 0, 0, 0);

    public int Total => Success + Failure + Warning + Indeterminate + NotTested;

    public int CountOf(DiagnosticStatus status) =>
        status switch
        {
            DiagnosticStatus.Success => Success,
            DiagnosticStatus.Failure => Failure,
            DiagnosticStatus.Warning => Warning,
            DiagnosticStatus.Indeterminate => Indeterminate,
            DiagnosticStatus.NotTested => NotTested,
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };
}

public sealed record DiagnosticSummary(
    DiagnosticStatusCounts Counts,
    string Outcome,
    string Headline,
    string Detail);

public sealed record DiagnosticRunResult(
    string ModuleId,
    string ModuleVersion,
    IReadOnlyList<ProbeRunResult> Probes,
    DiagnosticSummary Summary,
    DiagnosticTargets Targets,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc,
    bool Cancelled);
