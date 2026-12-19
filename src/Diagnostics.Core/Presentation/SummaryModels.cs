// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Views;
using Diagnostics.Core.Contracts;

namespace Diagnostics.Core.Presentation;

public sealed record ProbeSummaryItem(
    string ProbeId,
    string Title,
    string? StatusValue,
    string StatusLabel,
    string Summary,
    long DurationMilliseconds,
    string Target,
    bool IsSelected);

public sealed record SummarySnapshot(
    string ModuleId,
    string ModuleDisplayName,
    string ModuleVersion,
    DiagnosticTargets Targets,
    bool IsRunning,
    bool CanRun,
    bool CanCancel,
    bool HasReport,
    DiagnosticSummary Summary,
    IReadOnlyList<ProbeSummaryItem> Probes,
    string? StatusMessage,
    string? ValidationError)
{
    public bool HasResult { get; init; }

    public bool IsHistorical { get; init; }

    public string? RunTimestampUtc { get; init; }
}

public interface ISummaryView : IView
{
    event Action<DiagnosticTargets>? RunRequested;

    event Action? CancelRequested;

    event Action<string>? ProbeSelected;

    void ShowSummary(SummarySnapshot snapshot);

    void ShowTargets(DiagnosticTargets targets);
}
