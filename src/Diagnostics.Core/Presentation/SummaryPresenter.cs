// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Presenters;
using Core.Results;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Reports;

namespace Diagnostics.Core.Presentation;

public sealed class SummaryPresenter : PresenterBase<ISummaryView>
{
    private readonly IDiagnosticModuleRegistry _registry;
    private readonly IDiagnosticEngine _engine;
    private readonly DiagnosticSession _session;
    private readonly IDiagnosticSettingsStore _settingsStore;
    private readonly IDiagnosticReportBuilder _reportBuilder;
    private readonly IReportStore _reportStore;
    private readonly IDiagnosticsClock _clock;
    private readonly Dictionary<string, ProbeResult> _liveResults = new(StringComparer.Ordinal);
    private string? _moduleId;
    private DiagnosticReport? _report;
    private string? _liveRunningProbeId;
    private CancellationTokenSource? _runCancellation;
    private bool _isRunning;
    private string? _statusMessage;
    private string? _validationError;

    public SummaryPresenter(
        ISummaryView view,
        IDiagnosticModuleRegistry registry,
        IDiagnosticEngine engine,
        DiagnosticSession session,
        IDiagnosticSettingsStore settingsStore,
        IDiagnosticReportBuilder reportBuilder,
        IReportStore reportStore,
        IDiagnosticsClock clock)
        : base(view)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(reportBuilder);
        ArgumentNullException.ThrowIfNull(reportStore);
        ArgumentNullException.ThrowIfNull(clock);

        _registry = registry;
        _engine = engine;
        _session = session;
        _settingsStore = settingsStore;
        _reportBuilder = reportBuilder;
        _reportStore = reportStore;
        _clock = clock;

        View.RunRequested += OnRunRequested;
        View.CancelRequested += OnCancelRequested;
        View.ProbeSelected += OnProbeSelected;
        _session.Changed += OnSessionChanged;
    }

    protected override async ValueTask OnInitializeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var targets = _settingsStore.Load();
        _session.SetTargets(targets);
        View.ShowTargets(targets);

        if (_session.SelectedModuleId is not null &&
            _registry.FindModule(_session.SelectedModuleId).IsSuccess)
        {
            _moduleId = _session.SelectedModuleId;
        }
        else if (_registry.Modules.Count > 0)
        {
            _moduleId = _registry.Modules[0].Descriptor.Id;
            _session.SelectModule(_moduleId);
        }

        var listed = await _reportStore.ListHistoryAsync(cancellationToken).ConfigureAwait(true);

        if (listed.IsSuccess)
        {
            _session.SetHistory(listed.Value);

            if (_session.CurrentReport is null && listed.Value.Count > 0)
            {
                var latest = await _reportStore
                    .LoadRunAsync(listed.Value[0].RunId, cancellationToken)
                    .ConfigureAwait(true);

                if (latest.IsSuccess)
                {
                    _moduleId = latest.Value.ModuleId;
                    _report = latest.Value;
                    _session.SetReport(latest.Value);
                }
            }
        }

        Publish();
    }

    protected override ValueTask OnDisposeAsync()
    {
        View.RunRequested -= OnRunRequested;
        View.CancelRequested -= OnCancelRequested;
        View.ProbeSelected -= OnProbeSelected;
        _session.Changed -= OnSessionChanged;
        _runCancellation?.Cancel();
        return ValueTask.CompletedTask;
    }

    public async Task RunAsync(DiagnosticTargets targets, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(targets);

        if (_isRunning)
        {
            return;
        }

        _validationError = null;

        if (_moduleId is null || _registry.FindModule(_moduleId).IsFailure)
        {
            _validationError = "No diagnostic module is selected.";
            Publish();
            return;
        }

        var host = DiagnosticTargetValidator.ValidateDnsHost(targets.DnsHost);

        if (host.IsFailure)
        {
            ReportValidationFailure(host.Error);
            return;
        }

        var url = DiagnosticTargetValidator.ValidateHttpsUrl(targets.HttpsUrl);

        if (url.IsFailure)
        {
            ReportValidationFailure(url.Error);
            return;
        }

        var normalized = new DiagnosticTargets(host.Value, url.Value.AbsoluteUri);
        var saved = _settingsStore.Save(normalized);
        _statusMessage = saved.IsFailure ? saved.Error.Message : null;
        _session.SetTargets(normalized);
        View.ShowTargets(normalized);
        _report = null;
        _session.ClearRun();
        _liveResults.Clear();
        _liveRunningProbeId = null;
        var moduleId = _moduleId;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _runCancellation = linked;
        _isRunning = true;
        SetBusy(true);

        try
        {
            Publish();
            var progress = new Progress<ProbeRunProgress>(OnProbeProgress);
            var runResult = await _engine
                .RunAsync(new DiagnosticRunRequest(moduleId, normalized), progress, linked.Token)
                .ConfigureAwait(true);

            if (runResult.IsFailure)
            {
                _statusMessage = runResult.Error.Message;
                View.ShowError(runResult.Error);
            }
            else
            {
                var run = runResult.Value;
                var report = await _reportBuilder.BuildAsync(run, CancellationToken.None).ConfigureAwait(true);
                _report = report;
                _moduleId = run.ModuleId;
                _session.SetRun(run);
                _session.SetReport(report);

                var stored = await _reportStore.SaveLocalAsync(report, CancellationToken.None).ConfigureAwait(true);
                _statusMessage = stored.IsSuccess
                    ? "Local report saved."
                    : $"Local report not saved: {stored.Error.Message}";

                var listed = await _reportStore.ListHistoryAsync(CancellationToken.None).ConfigureAwait(true);

                if (listed.IsSuccess)
                {
                    _session.SetHistory(listed.Value);
                }
            }
        }
        catch (OperationCanceledException)
        {
            _statusMessage = "Diagnostic cancelled.";
        }
        finally
        {
            _isRunning = false;
            _runCancellation = null;

            lock (_liveResults)
            {
                _liveResults.Clear();
                _liveRunningProbeId = null;
            }

            SetBusy(false);
        }

        Publish();
    }

    public void Cancel()
    {
        if (!_isRunning || _runCancellation is null)
        {
            return;
        }

        _runCancellation.Cancel();
        _statusMessage = "Cancellation requested…";
        Publish();
    }

    public void SelectProbe(string probeId)
    {
        if (_moduleId is not null && _registry.FindProbe(_moduleId, probeId).IsSuccess)
        {
            _session.SelectProbe(probeId);
            Publish();
        }
    }

    private void OnRunRequested(DiagnosticTargets targets) => _ = RunFromViewAsync(targets);

    private async Task RunFromViewAsync(DiagnosticTargets targets)
    {
        try
        {
            await RunAsync(targets).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _statusMessage = $"Internal presenter error: {exception.GetType().Name}.";
            Publish();
        }
    }

    private void OnCancelRequested() => Cancel();

    private void OnProbeSelected(string probeId) => SelectProbe(probeId);

    private void OnProbeProgress(ProbeRunProgress progress)
    {
        lock (_liveResults)
        {
            if (!_isRunning)
            {
                return;
            }

            if (progress.IsRunning)
            {
                _liveRunningProbeId = progress.ProbeId;
            }
            else
            {
                if (progress.Result is not null)
                {
                    _liveResults[progress.ProbeId] = progress.Result;
                }

                if (string.Equals(_liveRunningProbeId, progress.ProbeId, StringComparison.Ordinal))
                {
                    _liveRunningProbeId = null;
                }
            }
        }

        Publish();
    }

    private void OnSessionChanged()
    {
        var moduleChanged = !string.Equals(_session.SelectedModuleId, _moduleId, StringComparison.Ordinal);
        var sessionReport = _session.CurrentReport;
        var reportChanged = !string.Equals(sessionReport?.RunId, _report?.RunId, StringComparison.Ordinal);

        if (moduleChanged)
        {
            _moduleId = _session.SelectedModuleId;
            _validationError = null;
        }

        if (reportChanged)
        {
            _report = sessionReport;
            _validationError = null;

            if (!_isRunning)
            {
                _statusMessage = null;
            }
        }

        if (moduleChanged || reportChanged)
        {
            Publish();
        }
    }

    private void ReportValidationFailure(CoreError error)
    {
        _validationError = error.Message;
        _statusMessage = null;
        Publish();
        View.ShowError(error);
    }

    private void Publish()
    {
        IDiagnosticModule? selectedModule = null;

        if (_moduleId is not null)
        {
            var found = _registry.FindModule(_moduleId);

            if (found.IsSuccess)
            {
                selectedModule = found.Value;
            }
        }

        if (selectedModule is null)
        {
            var emptySummary = DiagnosticSummaryCalculator.Calculate([]);
            View.ShowSummary(new SummarySnapshot(
                _moduleId ?? string.Empty,
                "No module",
                string.Empty,
                _session.Targets,
                _isRunning,
                CanRun: false,
                CanCancel: _isRunning,
                HasReport: false,
                emptySummary,
                [],
                _statusMessage,
                _validationError));
            return;
        }

        var module = selectedModule;
        var report = _session.CurrentReport is { } current &&
            string.Equals(current.ModuleId, module.Descriptor.Id, StringComparison.Ordinal)
                ? current
                : null;
        var probes = new List<ProbeSummaryItem>(module.Descriptor.Probes.Count);
        DiagnosticStatusCounts liveCounts;

        lock (_liveResults)
        {
            foreach (var descriptor in module.Descriptor.Probes)
            {
                var probeReport = report?.Probes
                    .FirstOrDefault(item => string.Equals(item.ProbeId, descriptor.Id, StringComparison.Ordinal));
                _liveResults.TryGetValue(descriptor.Id, out var liveResult);
                var statusValue = probeReport?.Status ?? liveResult?.Status.ToMachineValue();
                var statusLabel = probeReport?.StatusLabel
                    ?? (liveResult is not null
                        ? liveResult.Status.ToLabel()
                        : string.Equals(_liveRunningProbeId, descriptor.Id, StringComparison.Ordinal)
                            ? "Running"
                            : _isRunning ? "Pending" : "Not executed");
                var summary = probeReport?.Measurement.Summary
                    ?? (liveResult is not null
                        ? liveResult.Measurement.Summary
                        : string.Equals(_liveRunningProbeId, descriptor.Id, StringComparison.Ordinal)
                            ? "Running…"
                            : "Not executed.");
                probes.Add(new ProbeSummaryItem(
                    descriptor.Id,
                    descriptor.Title,
                    statusValue,
                    statusLabel,
                    summary,
                    probeReport?.DurationMilliseconds ?? liveResult?.DurationMilliseconds ?? 0,
                    probeReport?.Target ?? liveResult?.Target ?? descriptor.Title,
                    string.Equals(_session.SelectedProbeId, descriptor.Id, StringComparison.Ordinal)));
            }

            liveCounts = LiveCounts(module);
        }

        var summaryValue = report is not null
            ? new DiagnosticSummary(
                new DiagnosticStatusCounts(
                    report.Summary.Success,
                    report.Summary.Failure,
                    report.Summary.Warning,
                    report.Summary.Indeterminate,
                    report.Summary.NotTested),
                report.Outcome,
                report.Headline,
                report.Detail)
            : new DiagnosticSummary(
                liveCounts,
                DiagnosticSummaryCalculator.OutcomeIncomplete,
                _isRunning ? "Diagnostic running" : "No diagnostic executed",
                _isRunning ? "Measurements are in progress." : "Run the diagnostic to obtain results.");

        View.ShowSummary(new SummarySnapshot(
            module.Descriptor.Id,
            module.Descriptor.DisplayName,
            module.Descriptor.Version,
            _session.Targets,
            _isRunning,
            CanRun: !_isRunning,
            CanCancel: _isRunning,
            HasReport: report is not null,
            summaryValue,
            probes,
            _statusMessage,
            _validationError)
        {
            HasResult = report is not null || _isRunning || _liveResults.Count > 0,
            IsHistorical = report is not null && _session.CurrentRun is null,
            RunTimestampUtc = report?.TimestampUtc ?? (_session.CurrentRun is { } run ? DiagnosticReportBuilder.FormatUtc(run.CompletedAtUtc) : null),
        });
    }

    private DiagnosticStatusCounts LiveCounts(IDiagnosticModule module)
    {
        var success = 0;
        var failure = 0;
        var warning = 0;
        var indeterminate = 0;
        var notTested = 0;

        foreach (var descriptor in module.Descriptor.Probes)
        {
            if (!_liveResults.TryGetValue(descriptor.Id, out var result))
            {
                continue;
            }

            switch (result.Status)
            {
                case DiagnosticStatus.Success:
                    success++;
                    break;
                case DiagnosticStatus.Failure:
                    failure++;
                    break;
                case DiagnosticStatus.Warning:
                    warning++;
                    break;
                case DiagnosticStatus.Indeterminate:
                    indeterminate++;
                    break;
                case DiagnosticStatus.NotTested:
                    notTested++;
                    break;
            }
        }

        return new DiagnosticStatusCounts(success, failure, warning, indeterminate, notTested);
    }
}
