// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Diagnostics.Core.Contracts;

public sealed record ProbeContext(DiagnosticTargets Targets, string ResultVersion = ProbeResult.CurrentResultVersion);

public sealed record ProbeRunProgress(string ProbeId, bool IsRunning, ProbeResult? Result);

public interface IDiagnosticProbe
{
    ProbeDescriptor Descriptor { get; }

    string ResolveTarget(ProbeContext context);

    Task<ProbeOutcome> ExecuteAsync(ProbeContext context, CancellationToken cancellationToken);
}

public interface IDiagnosticModule
{
    ModuleDescriptor Descriptor { get; }

    IReadOnlyList<IDiagnosticProbe> Probes { get; }
}
