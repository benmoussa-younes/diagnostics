// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Views;

namespace Diagnostics.Core.Presentation;

public sealed record ReportSnapshot(
    bool HasReport,
    string LocalJson,
    string? ModuleTitle,
    string? TimestampUtc,
    string? ExportStatus,
    string SuggestedFileName)
{
    public string? RunId { get; init; }

    public IReadOnlyList<string> RedactedLabels { get; init; } = [];
}

public interface IReportView : IView
{
    event Action? ExportRequested;

    void ShowReport(ReportSnapshot snapshot);
}
