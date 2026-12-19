// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Diagnostics.Core.Contracts;
using Diagnostics.Core.Reports;

namespace Diagnostics.Core.Presentation;

public sealed class DiagnosticSession
{
    private readonly object _gate = new();
    private string? _selectedModuleId;
    private string? _selectedProbeId;
    private DiagnosticTargets _targets = DiagnosticTargets.Default;
    private DiagnosticRunResult? _currentRun;
    private DiagnosticReport? _currentReport;
    private ExportedDiagnosticReport? _currentExport;
    private IReadOnlyList<ReportHistoryEntry> _history = [];

    public event Action? Changed;

    public string? SelectedModuleId
    {
        get
        {
            lock (_gate)
            {
                return _selectedModuleId;
            }
        }
    }

    public string? SelectedProbeId
    {
        get
        {
            lock (_gate)
            {
                return _selectedProbeId;
            }
        }
    }

    public DiagnosticTargets Targets
    {
        get
        {
            lock (_gate)
            {
                return _targets;
            }
        }
    }

    public DiagnosticRunResult? CurrentRun
    {
        get
        {
            lock (_gate)
            {
                return _currentRun;
            }
        }
    }

    public DiagnosticReport? CurrentReport
    {
        get
        {
            lock (_gate)
            {
                return _currentReport;
            }
        }
    }

    public ExportedDiagnosticReport? CurrentExport
    {
        get
        {
            lock (_gate)
            {
                return _currentExport;
            }
        }
    }

    public IReadOnlyList<ReportHistoryEntry> History
    {
        get
        {
            lock (_gate)
            {
                return _history;
            }
        }
    }

    public void SelectModule(string moduleId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleId);

        var changed = false;

        lock (_gate)
        {
            if (!string.Equals(_selectedModuleId, moduleId, StringComparison.Ordinal))
            {
                _selectedModuleId = moduleId;
                _selectedProbeId = null;
                _currentRun = null;
                _currentReport = null;
                _currentExport = null;
                changed = true;
            }
        }

        if (changed)
        {
            RaiseChanged();
        }
    }

    public void SelectProbe(string? probeId)
    {
        var changed = false;

        lock (_gate)
        {
            if (!string.Equals(_selectedProbeId, probeId, StringComparison.Ordinal))
            {
                _selectedProbeId = probeId;
                changed = true;
            }
        }

        if (changed)
        {
            RaiseChanged();
        }
    }

    public void SetTargets(DiagnosticTargets targets)
    {
        ArgumentNullException.ThrowIfNull(targets);

        lock (_gate)
        {
            _targets = targets;
        }
    }

    public void SetRun(DiagnosticRunResult run)
    {
        ArgumentNullException.ThrowIfNull(run);

        lock (_gate)
        {
            _selectedModuleId = run.ModuleId;
            _selectedProbeId = null;
            _currentRun = run;
            _currentReport = null;
            _currentExport = null;
        }

        RaiseChanged();
    }

    public void ClearRun()
    {
        var changed = false;

        lock (_gate)
        {
            if (_currentRun is not null ||
                _currentReport is not null ||
                _currentExport is not null ||
                _selectedProbeId is not null)
            {
                _selectedProbeId = null;
                _currentRun = null;
                _currentReport = null;
                _currentExport = null;
                changed = true;
            }
        }

        if (changed)
        {
            RaiseChanged();
        }
    }

    public void SetReport(DiagnosticReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        lock (_gate)
        {
            _selectedModuleId = string.IsNullOrWhiteSpace(report.ModuleId) ? _selectedModuleId : report.ModuleId;
            _selectedProbeId = null;
            _currentReport = report;
            _currentExport = null;
        }

        RaiseChanged();
    }

    public void SetExport(ExportedDiagnosticReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        lock (_gate)
        {
            _currentExport = report;
        }

        RaiseChanged();
    }

    public void SetHistory(IReadOnlyList<ReportHistoryEntry> history)
    {
        ArgumentNullException.ThrowIfNull(history);

        lock (_gate)
        {
            _history = history.ToArray();
        }

        RaiseChanged();
    }

    public void ClearCurrent()
    {
        lock (_gate)
        {
            _selectedProbeId = null;
            _currentRun = null;
            _currentReport = null;
            _currentExport = null;
        }

        RaiseChanged();
    }

    private void RaiseChanged() => Changed?.Invoke();
}
