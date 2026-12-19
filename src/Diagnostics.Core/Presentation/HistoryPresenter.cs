// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Core.Mvp.Presenters;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Reports;

namespace Diagnostics.Core.Presentation;

public sealed class HistoryPresenter : PresenterBase<IHistoryView>
{
    private readonly IReportStore _store;
    private readonly DiagnosticSession _session;
    private readonly IDiagnosticsClock _clock;
    private string? _statusMessage;

    public HistoryPresenter(
        IHistoryView view,
        IReportStore store,
        DiagnosticSession session,
        IDiagnosticsClock clock)
        : base(view)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(clock);

        _store = store;
        _session = session;
        _clock = clock;

        View.RunSelected += OnRunSelected;
        View.ClearRequested += OnClearRequested;
        _session.Changed += OnSessionChanged;
    }

    protected override async ValueTask OnInitializeAsync(CancellationToken cancellationToken)
    {
        var listed = await _store.ListHistoryAsync(cancellationToken).ConfigureAwait(true);

        if (listed.IsSuccess)
        {
            _session.SetHistory(listed.Value);
        }
        else
        {
            _statusMessage = listed.Error.Message;
        }

        Publish();
    }

    protected override ValueTask OnDisposeAsync()
    {
        View.RunSelected -= OnRunSelected;
        View.ClearRequested -= OnClearRequested;
        _session.Changed -= OnSessionChanged;
        return ValueTask.CompletedTask;
    }

    public async Task SelectRunAsync(string runId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(runId))
        {
            return;
        }

        var loaded = await _store.LoadRunAsync(runId, cancellationToken).ConfigureAwait(true);

        if (loaded.IsFailure)
        {
            _statusMessage = loaded.Error.Message;
            Publish();
            return;
        }

        var report = loaded.Value;
        _statusMessage = null;
        _session.ClearCurrent();
        _session.SelectModule(report.ModuleId);
        _session.SetReport(report);
        _session.SelectProbe(null);
        Publish();
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        var cleared = await _store.ClearHistoryAsync(cancellationToken).ConfigureAwait(true);

        if (cleared.IsFailure)
        {
            _statusMessage = cleared.Error.Message;
            Publish();
            return;
        }

        _statusMessage = "History cleared.";
        _session.SetHistory([]);
        _session.ClearCurrent();
        Publish();
    }

    private void OnRunSelected(string runId) => _ = SelectRunFromViewAsync(runId);

    private async Task SelectRunFromViewAsync(string runId)
    {
        try
        {
            await SelectRunAsync(runId).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _statusMessage = $"Internal history error: {exception.GetType().Name}.";
            Publish();
        }
    }

    private void OnClearRequested() => _ = ClearFromViewAsync();

    private async Task ClearFromViewAsync()
    {
        try
        {
            await ClearAsync().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _statusMessage = $"Internal history error: {exception.GetType().Name}.";
            Publish();
        }
    }

    private void OnSessionChanged() => Publish();

    private void Publish()
    {
        var history = _session.History;
        var currentRunId = _session.CurrentReport?.RunId;
        var today = _clock.UtcNow.UtcDateTime.Date;
        var groups = new List<HistoryGroupSnapshot>();
        var todayRuns = new List<HistoryRunItem>();
        var yesterdayRuns = new List<HistoryRunItem>();
        var earlierRuns = new List<HistoryRunItem>();

        foreach (var entry in history)
        {
            var item = new HistoryRunItem(
                entry.RunId,
                TimeLabel(entry.TimestampUtc),
                entry.Outcome,
                OutcomeLabel(entry.Outcome),
                DurationLabel(entry.DurationMilliseconds),
                string.Equals(entry.RunId, currentRunId, StringComparison.Ordinal));
            var date = ParseDate(entry.TimestampUtc);

            if (date == today)
            {
                todayRuns.Add(item);
            }
            else if (date == today.AddDays(-1))
            {
                yesterdayRuns.Add(item);
            }
            else
            {
                earlierRuns.Add(item);
            }
        }

        if (todayRuns.Count > 0)
        {
            groups.Add(new HistoryGroupSnapshot("Today", todayRuns));
        }

        if (yesterdayRuns.Count > 0)
        {
            groups.Add(new HistoryGroupSnapshot("Yesterday", yesterdayRuns));
        }

        if (earlierRuns.Count > 0)
        {
            groups.Add(new HistoryGroupSnapshot("Earlier", earlierRuns));
        }

        View.ShowHistory(new HistorySnapshot(
            groups,
            history.Count > 0,
            history.Count > 0,
            currentRunId,
            _statusMessage));
    }

    private static string OutcomeLabel(string outcome) =>
        outcome switch
        {
            DiagnosticSummaryCalculator.OutcomeSuccess => "Success",
            DiagnosticSummaryCalculator.OutcomeFailure => "Failure",
            DiagnosticSummaryCalculator.OutcomeWarning => "Warning",
            _ => "Incomplete",
        };

    private static string TimeLabel(string timestampUtc) =>
        DateTimeOffset.TryParse(
            timestampUtc,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var parsed)
                ? parsed.ToString("HH:mm", CultureInfo.InvariantCulture)
                : string.Empty;

    private static DateTime ParseDate(string timestampUtc) =>
        DateTimeOffset.TryParse(
            timestampUtc,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var parsed)
                ? parsed.UtcDateTime.Date
                : DateTime.MinValue;

    private static string DurationLabel(long durationMilliseconds) =>
        durationMilliseconds < 1_000
            ? $"{durationMilliseconds.ToString(CultureInfo.InvariantCulture)} ms"
            : (durationMilliseconds / 1_000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s";
}
