// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Presentation;

namespace Diagnostics.Core.Tests.Fakes;

internal sealed class FakeCatalogView : ICatalogView
{
    public event Action<string>? ModuleSelected;

    public CatalogSnapshot? Snapshot { get; private set; }

    public bool IsBusy { get; private set; }

    public CoreError? Error { get; private set; }

    public int ShowCount { get; private set; }

    public void ShowCatalog(CatalogSnapshot snapshot)
    {
        Snapshot = snapshot;
        ShowCount++;
    }

    public void SetBusy(bool busy) => IsBusy = busy;

    public void ShowError(CoreError error) => Error = error;

    public void RequestModule(string moduleId) => ModuleSelected?.Invoke(moduleId);
}

internal sealed class FakeSummaryView : ISummaryView
{
    public event Action<DiagnosticTargets>? RunRequested;

    public event Action? CancelRequested;

    public event Action<string>? ProbeSelected;

    public SummarySnapshot? Snapshot { get; private set; }

    public DiagnosticTargets? Targets { get; private set; }

    public bool IsBusy { get; private set; }

    public CoreError? Error { get; private set; }

    public int ShowCount { get; private set; }

    public List<bool> BusyHistory { get; } = [];

    public void ShowSummary(SummarySnapshot snapshot)
    {
        Snapshot = snapshot;
        ShowCount++;
    }

    public void ShowTargets(DiagnosticTargets targets) => Targets = targets;

    public void SetBusy(bool busy)
    {
        IsBusy = busy;
        BusyHistory.Add(busy);
    }

    public void ShowError(CoreError error) => Error = error;

    public void RequestRun(DiagnosticTargets targets) => RunRequested?.Invoke(targets);

    public void RequestCancel() => CancelRequested?.Invoke();

    public void RequestProbe(string probeId) => ProbeSelected?.Invoke(probeId);
}

internal sealed class FakeDetailView : IDetailView
{
    public DetailSnapshot? Snapshot { get; private set; }

    public bool IsBusy { get; private set; }

    public CoreError? Error { get; private set; }

    public int ShowCount { get; private set; }

    public void ShowDetail(DetailSnapshot snapshot)
    {
        Snapshot = snapshot;
        ShowCount++;
    }

    public void SetBusy(bool busy) => IsBusy = busy;

    public void ShowError(CoreError error) => Error = error;
}

internal sealed class FakeHistoryView : IHistoryView
{
    public event Action<string>? RunSelected;

    public event Action? ClearRequested;

    public HistorySnapshot? Snapshot { get; private set; }

    public bool IsBusy { get; private set; }

    public CoreError? Error { get; private set; }

    public int ShowCount { get; private set; }

    public void ShowHistory(HistorySnapshot snapshot)
    {
        Snapshot = snapshot;
        ShowCount++;
    }

    public void SetBusy(bool busy) => IsBusy = busy;

    public void ShowError(CoreError error) => Error = error;

    public void RequestRun(string runId) => RunSelected?.Invoke(runId);

    public void RequestClear() => ClearRequested?.Invoke();
}

internal sealed class FakeReportView : IReportView
{
    public event Action? ExportRequested;

    public ReportSnapshot? Snapshot { get; private set; }

    public bool IsBusy { get; private set; }

    public CoreError? Error { get; private set; }

    public int ShowCount { get; private set; }

    public void ShowReport(ReportSnapshot snapshot)
    {
        Snapshot = snapshot;
        ShowCount++;
    }

    public void SetBusy(bool busy) => IsBusy = busy;

    public void ShowError(CoreError error) => Error = error;

    public void RequestExport() => ExportRequested?.Invoke();
}
