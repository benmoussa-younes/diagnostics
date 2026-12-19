// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Models;
using Core.Results;
using Diagnostics.Core.Contracts;

namespace Diagnostics.Core.Presentation;

public interface IDiagnosticSettingsStore
{
    DiagnosticTargets Load();

    Result<Unit> Save(DiagnosticTargets targets);
}
