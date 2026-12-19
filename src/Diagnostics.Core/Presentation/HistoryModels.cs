// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Views;

namespace Diagnostics.Core.Presentation;

public sealed record HistoryRunItem(
    string RunId,
    string TimeLabel,
    string Outcome,
    string OutcomeLabel,
    string DurationLabel,
    bool IsSelected);

public sealed record HistoryGroupSnapshot(string Label, IReadOnlyList<HistoryRunItem> Runs);

public sealed record HistorySnapshot(
    IReadOnlyList<HistoryGroupSnapshot> Groups,
    bool HasRuns,
    bool CanClear,
    string? SelectedRunId,
    string? StatusMessage);

public interface IHistoryView : IView
{
    event Action<string>? RunSelected;

    event Action? ClearRequested;

    void ShowHistory(HistorySnapshot snapshot);
}
