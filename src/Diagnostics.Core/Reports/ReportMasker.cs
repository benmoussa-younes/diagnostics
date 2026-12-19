// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.RegularExpressions;

namespace Diagnostics.Core.Reports;

public interface IReportMasker
{
    ExportedDiagnosticReport Mask(DiagnosticReport report);
}

public sealed partial class ReportMasker : IReportMasker
{
    private const string RedactedInterface = "[redacted]";

    [GeneratedRegex(@"(?<![0-9A-Za-z])(?:wlx|enx)[0-9a-fA-F]{12}(?![0-9A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MacInterfaceNamePattern();

    public ExportedDiagnosticReport Mask(DiagnosticReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var redacted = new SortedSet<string>(StringComparer.Ordinal);
        var probes = new List<ProbeReport>(report.Probes.Count);
        var macInterfaceRedacted = false;

        foreach (var probe in report.Probes)
        {
            var metrics = new List<ReportMetric>(probe.Measurement.Metrics.Count);

            foreach (var metric in probe.Measurement.Metrics)
            {
                if (metric.Sensitivity is { Length: > 0 } sensitivity)
                {
                    redacted.Add(sensitivity);
                    continue;
                }

                metrics.Add(new ReportMetric(
                    RedactMacInterfaceName(metric.Name, ref macInterfaceRedacted),
                    RedactMacInterfaceName(metric.Value, ref macInterfaceRedacted),
                    metric.Sensitivity));
            }

            var evidence = new List<ReportEvidence>(probe.Evidence.Count);

            foreach (var item in probe.Evidence)
            {
                if (item.Sensitivity is { Length: > 0 } sensitivity)
                {
                    redacted.Add(sensitivity);
                    continue;
                }

                evidence.Add(new ReportEvidence(
                    RedactMacInterfaceName(item.Label, ref macInterfaceRedacted),
                    RedactMacInterfaceName(item.Value, ref macInterfaceRedacted),
                    item.Sensitivity));
            }

            var limits = new List<string>(probe.Limits.Count);

            foreach (var limit in probe.Limits)
            {
                limits.Add(RedactMacInterfaceName(limit, ref macInterfaceRedacted));
            }

            probes.Add(probe with
            {
                Target = RedactMacInterfaceName(probe.Target, ref macInterfaceRedacted),
                Measurement = new ReportMeasurement(
                    RedactMacInterfaceName(probe.Measurement.Summary, ref macInterfaceRedacted),
                    metrics),
                Evidence = evidence,
                Interpretation = RedactMacInterfaceName(probe.Interpretation, ref macInterfaceRedacted),
                Limits = limits,
            });
        }

        var headline = RedactMacInterfaceName(report.Headline, ref macInterfaceRedacted);
        var detail = RedactMacInterfaceName(report.Detail, ref macInterfaceRedacted);

        if (macInterfaceRedacted)
        {
            redacted.Add("mac_address");
        }

        return new ExportedDiagnosticReport(
            report.SchemaVersion,
            report.RunId,
            report.ApplicationVersion,
            report.ModuleId,
            report.ModuleVersion,
            report.TimestampUtc,
            report.Outcome,
            headline,
            detail,
            report.Summary,
            report.Environment,
            probes,
            new ExportRedaction("default", redacted.ToArray()));
    }

    private static string RedactMacInterfaceName(string value, ref bool redacted)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        var replaced = MacInterfaceNamePattern().Replace(value, RedactedInterface);

        if (!string.Equals(replaced, value, StringComparison.Ordinal))
        {
            redacted = true;
        }

        return replaced;
    }
}
