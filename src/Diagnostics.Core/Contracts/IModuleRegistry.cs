// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Models;
using Core.Results;

namespace Diagnostics.Core.Contracts;

public interface IDiagnosticModuleRegistry
{
    IReadOnlyList<IDiagnosticModule> Modules { get; }

    Result<Unit> Register(IDiagnosticModule diagnosticModule);

    Result<IDiagnosticModule> FindModule(string moduleId);

    Result<IDiagnosticProbe> FindProbe(string moduleId, string probeId);
}
