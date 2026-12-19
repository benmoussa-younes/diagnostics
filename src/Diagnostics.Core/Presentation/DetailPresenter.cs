// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Presenters;
using Diagnostics.Core.Contracts;

namespace Diagnostics.Core.Presentation;

public sealed class DetailPresenter : PresenterBase<IDetailView>
{
    private readonly IDiagnosticModuleRegistry _registry;
    private readonly DiagnosticSession _session;

    public DetailPresenter(IDetailView view, IDiagnosticModuleRegistry registry, DiagnosticSession session)
        : base(view)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(session);

        _registry = registry;
        _session = session;
        _session.Changed += OnSessionChanged;
    }

    protected override ValueTask OnInitializeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Publish();
        return ValueTask.CompletedTask;
    }

    protected override ValueTask OnDisposeAsync()
    {
        _session.Changed -= OnSessionChanged;
        return ValueTask.CompletedTask;
    }

    private void OnSessionChanged() => Publish();

    private void Publish()
    {
        var moduleId = _session.SelectedModuleId;
        var probeId = _session.SelectedProbeId;

        if (moduleId is null || string.IsNullOrWhiteSpace(probeId))
        {
            View.ShowDetail(Empty(string.Empty, string.Empty, "Select a probe to see details."));
            return;
        }

        var report = _session.CurrentReport;
        var moduleResult = _registry.FindModule(moduleId);

        var probeReport = report?.Probes
            .FirstOrDefault(item => string.Equals(item.ProbeId, probeId, StringComparison.Ordinal));

        if (probeReport is not null)
        {
            View.ShowDetail(new DetailSnapshot(
                probeReport.ProbeId,
                probeReport.Title,
                string.Empty,
                probeReport.Status,
                probeReport.StatusLabel,
                probeReport.Target,
                probeReport.DurationMilliseconds,
                probeReport.Measurement.Summary,
                probeReport.Measurement.Metrics
                    .Select(metric => new DetailMetric(metric.Name, metric.Value, metric.Sensitivity is { Length: > 0 }))
                    .ToArray(),
                probeReport.Evidence
                    .Select(item => new DetailEvidence(item.Label, item.Value, item.Sensitivity is { Length: > 0 }))
                    .ToArray(),
                probeReport.Interpretation,
                probeReport.Limits,
                probeReport.Dependencies,
                probeReport.Essential,
                probeReport.ErrorCode,
                null));
            return;
        }

        ProbeDescriptor? descriptor = null;

        if (moduleResult.IsSuccess)
        {
            descriptor = moduleResult.Value.Descriptor.Probes
                .FirstOrDefault(item => string.Equals(item.Id, probeId, StringComparison.Ordinal));
        }

        if (descriptor is null)
        {
            View.ShowDetail(Empty(probeId, probeId, "Select a probe to see details."));
            return;
        }

        View.ShowDetail(new DetailSnapshot(
            descriptor.Id,
            descriptor.Title,
            descriptor.Description,
            null,
            "Not executed",
            descriptor.Title,
            0,
            string.Empty,
            [],
            [],
            string.Empty,
            [],
            descriptor.Dependencies,
            descriptor.Essential,
            null,
            "Run the diagnostic to see this probe."));
    }

    private static DetailSnapshot Empty(string probeId, string title, string message) =>
        new(
            probeId,
            title,
            string.Empty,
            null,
            "Pending",
            string.Empty,
            0,
            string.Empty,
            [],
            [],
            string.Empty,
            [],
            [],
            false,
            null,
            message);
}
