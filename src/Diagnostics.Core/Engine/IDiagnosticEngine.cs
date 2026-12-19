// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Diagnostics.Core.Contracts;

namespace Diagnostics.Core.Engine;

public interface IDiagnosticEngine
{
    Task<Result<DiagnosticRunResult>> RunAsync(
        DiagnosticRunRequest request,
        IProgress<ProbeRunProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
