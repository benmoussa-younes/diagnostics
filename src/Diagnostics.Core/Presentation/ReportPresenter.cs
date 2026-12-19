// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Core.Mvp.Presenters;
using Core.Mvp.Services;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Reports;

namespace Diagnostics.Core.Presentation;

public sealed class ReportPresenter : PresenterBase<IReportView>
{
    private readonly DiagnosticSession _session;
    private readonly IReportMasker _masker;
    private readonly IFilePicker _filePicker;
    private readonly IReportStore _reportStore;
    private readonly IDiagnosticsClock _clock;
    private string? _exportStatus;
    private string? _observedRunId;
    private string? _cachedRunId;
    private string _cachedJson = string.Empty;
    private List<string> _cachedRedactedLabels = [];
    private bool _exporting;

    public ReportPresenter(
        IReportView view,
        DiagnosticSession session,
        IReportMasker masker,
        IFilePicker filePicker,
        IReportStore reportStore,
        IDiagnosticsClock clock)
        : base(view)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(masker);
        ArgumentNullException.ThrowIfNull(filePicker);
        ArgumentNullException.ThrowIfNull(reportStore);
        ArgumentNullException.ThrowIfNull(clock);

        _session = session;
        _masker = masker;
        _filePicker = filePicker;
        _reportStore = reportStore;
        _clock = clock;

        View.ExportRequested += OnExportRequested;
        _session.Changed += OnSessionChanged;
    }

    protected override ValueTask OnInitializeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _observedRunId = _session.CurrentReport?.RunId;
        Publish();
        return ValueTask.CompletedTask;
    }

    protected override ValueTask OnDisposeAsync()
    {
        View.ExportRequested -= OnExportRequested;
        _session.Changed -= OnSessionChanged;
        return ValueTask.CompletedTask;
    }

    public async Task ExportAsync(CancellationToken cancellationToken = default)
    {
        if (_exporting)
        {
            return;
        }

        var report = _session.CurrentReport;

        if (report is null)
        {
            _exportStatus = "No local report to export.";
            Publish();
            return;
        }

        _exporting = true;

        try
        {
            var suggested = SuggestedFileName();
            var path = await _filePicker.SaveFileAsync(
                new SaveFilePickerOptions(
                    "Export masked report",
                    suggested,
                    [new FileTypeFilter("JSON report", ["*.json"])]),
                cancellationToken).ConfigureAwait(true);

            if (string.IsNullOrWhiteSpace(path))
            {
                _exportStatus = "Export cancelled.";
                Publish();
                return;
            }

            var masked = _masker.Mask(report);
            var saved = await _reportStore
                .SaveExportAsync(path, masked, cancellationToken)
                .ConfigureAwait(true);

            if (saved.IsFailure)
            {
                _exportStatus = saved.Error.Message;
                Publish();
                return;
            }

            _exportStatus = $"Masked report exported: {saved.Value}";
            _session.SetExport(masked);
            Publish();
        }
        catch (OperationCanceledException)
        {
            _exportStatus = "Export cancelled.";
            Publish();
        }
        finally
        {
            _exporting = false;
        }
    }

    private void OnExportRequested() => _ = ExportFromViewAsync();

    private async Task ExportFromViewAsync()
    {
        try
        {
            await ExportAsync().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _exportStatus = $"Internal export error: {exception.GetType().Name}.";
            Publish();
        }
    }

    private void OnSessionChanged()
    {
        var runId = _session.CurrentReport?.RunId;

        if (!string.Equals(runId, _observedRunId, StringComparison.Ordinal))
        {
            _observedRunId = runId;
            _exportStatus = null;
        }

        Publish();
    }

    private string SuggestedFileName()
    {
        var timestamp = _clock.UtcNow.ToUniversalTime().ToString("yyyyMMdd-HHmmss'Z'", CultureInfo.InvariantCulture);
        return $"diagnostics-report-{timestamp}-masked.json";
    }

    private void Publish()
    {
        var report = _session.CurrentReport;

        if (report is null)
        {
            _cachedRunId = null;
            _cachedJson = string.Empty;
            _cachedRedactedLabels = [];
            View.ShowReport(new ReportSnapshot(
                false,
                string.Empty,
                null,
                null,
                _exportStatus,
                SuggestedFileName()));
            return;
        }

        if (!string.Equals(_cachedRunId, report.RunId, StringComparison.Ordinal))
        {
            _cachedRunId = report.RunId;
            _cachedJson = DiagnosticReportSerializer.Serialize(report);
            _cachedRedactedLabels = RedactedLabels(report);
        }

        View.ShowReport(new ReportSnapshot(
            true,
            _cachedJson,
            report.ModuleId,
            report.TimestampUtc,
            _exportStatus,
            SuggestedFileName())
        {
            RunId = report.RunId,
            RedactedLabels = _cachedRedactedLabels,
        });
    }

    private static List<string> RedactedLabels(DiagnosticReport report)
    {
        var values = new HashSet<string>(StringComparer.Ordinal);

        foreach (var probe in report.Probes)
        {
            foreach (var metric in probe.Measurement.Metrics)
            {
                if (metric.Sensitivity is { Length: > 0 } sensitivity)
                {
                    values.Add(sensitivity);
                }
            }

            foreach (var item in probe.Evidence)
            {
                if (item.Sensitivity is { Length: > 0 } sensitivity)
                {
                    values.Add(sensitivity);
                }
            }
        }

        var labels = new List<string>();

        foreach (var value in new[] { "ssid", "mac_address", "public_ip", "dns_servers" })
        {
            if (values.Contains(value))
            {
                labels.Add(value switch
                {
                    "ssid" => "SSID",
                    "mac_address" => "MAC address",
                    "public_ip" => "Public IP",
                    "dns_servers" => "Selected DNS servers",
                    _ => value,
                });
            }
        }

        return labels;
    }
}
