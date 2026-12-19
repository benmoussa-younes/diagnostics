// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Models;
using Core.Results;

namespace Diagnostics.Core.Reports;

public interface IReportStore
{
    Task<Result<string>> SaveLocalAsync(
        DiagnosticReport report,
        CancellationToken cancellationToken = default);

    Task<Result<string>> SaveExportAsync(
        string destinationPath,
        ExportedDiagnosticReport report,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<ReportHistoryEntry>>> ListHistoryAsync(
        CancellationToken cancellationToken = default);

    Task<Result<DiagnosticReport>> LoadRunAsync(
        string runId,
        CancellationToken cancellationToken = default);

    Task<Result<Unit>> ClearHistoryAsync(CancellationToken cancellationToken = default);
}
