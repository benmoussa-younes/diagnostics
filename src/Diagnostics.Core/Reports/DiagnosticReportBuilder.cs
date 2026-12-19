// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Diagnostics.Core.Contracts;

namespace Diagnostics.Core.Reports;

public interface IDiagnosticReportBuilder
{
    Task<DiagnosticReport> BuildAsync(DiagnosticRunResult run, CancellationToken cancellationToken = default);
}

public sealed class DiagnosticReportBuilder : IDiagnosticReportBuilder
{
    private readonly IEnvironmentInfoProvider _environment;
    private readonly string _applicationVersion;

    public DiagnosticReportBuilder(IEnvironmentInfoProvider environment, string applicationVersion)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationVersion);

        _environment = environment;
        _applicationVersion = applicationVersion;
    }

    public async Task<DiagnosticReport> BuildAsync(
        DiagnosticRunResult run,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);

        var environment = await _environment.ReadAsync(cancellationToken).ConfigureAwait(false);
        var probes = new List<ProbeReport>(run.Probes.Count);

        foreach (var probe in run.Probes)
        {
            probes.Add(ToProbeReport(probe));
        }

        var counts = run.Summary.Counts;
        var timestamp = FormatUtc(run.CompletedAtUtc);

        return new DiagnosticReport(
            ReportSchema.CurrentVersion,
            CreateRunId(run.CompletedAtUtc),
            _applicationVersion,
            run.ModuleId,
            run.ModuleVersion,
            timestamp,
            run.Summary.Outcome,
            run.Summary.Headline,
            run.Summary.Detail,
            new ReportStatusCounts(
                counts.Success,
                counts.Failure,
                counts.Warning,
                counts.Indeterminate,
                counts.NotTested,
                counts.Total),
            new EnvironmentReport(
                environment.DebianVersion,
                environment.KernelVersion,
                environment.NetworkManagerVersion),
            probes);
    }

    public static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

    public static string CreateRunId(DateTimeOffset completedAtUtc)
    {
        var stamp = completedAtUtc.ToUniversalTime().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        return $"run-{stamp}Z-{suffix}";
    }

    public static bool IsSafeRunId(string? runId)
    {
        if (string.IsNullOrWhiteSpace(runId) || runId.Length > 80)
        {
            return false;
        }

        foreach (var character in runId)
        {
            if (!(char.IsAsciiLetterOrDigit(character) || character == '-'))
            {
                return false;
            }
        }

        return true;
    }

    private static ProbeReport ToProbeReport(ProbeRunResult probe)
    {
        var descriptor = probe.Descriptor;
        var result = probe.Result;
        var metrics = new List<ReportMetric>(result.Measurement.Metrics.Count);

        foreach (var metric in result.Measurement.Metrics)
        {
            metrics.Add(new ReportMetric(metric.Name, metric.Value, metric.Sensitivity?.ToMachineValue()));
        }

        var evidence = new List<ReportEvidence>(result.Evidence.Count);

        foreach (var item in result.Evidence)
        {
            evidence.Add(new ReportEvidence(item.Label, item.Value, item.Sensitivity?.ToMachineValue()));
        }

        return new ProbeReport(
            descriptor.Id,
            descriptor.Version,
            result.ResultVersion,
            descriptor.Title,
            result.Status.ToMachineValue(),
            result.Status.ToLabel(),
            result.Target,
            result.DurationMilliseconds,
            new ReportMeasurement(result.Measurement.Summary, metrics),
            evidence,
            result.Interpretation,
            result.Limits,
            descriptor.Dependencies,
            descriptor.Essential,
            result.ErrorCode);
    }
}
