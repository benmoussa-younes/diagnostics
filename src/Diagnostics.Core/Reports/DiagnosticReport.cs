// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Diagnostics.Core.Reports;

public static class ReportSchema
{
    public const string CurrentVersion = "0.1.0";
}

public sealed record ReportStatusCounts(
    int Success,
    int Failure,
    int Warning,
    int Indeterminate,
    int NotTested,
    int Total);

public sealed record EnvironmentReport(
    string? DebianVersion,
    string? KernelVersion,
    string? NetworkManagerVersion);

public sealed record ReportMetric(string Name, string Value, string? Sensitivity);

public sealed record ReportEvidence(string Label, string Value, string? Sensitivity);

public sealed record ReportMeasurement(string Summary, IReadOnlyList<ReportMetric> Metrics);

public sealed record ProbeReport(
    string ProbeId,
    string ProbeVersion,
    string ResultVersion,
    string Title,
    string Status,
    string StatusLabel,
    string Target,
    long DurationMilliseconds,
    ReportMeasurement Measurement,
    IReadOnlyList<ReportEvidence> Evidence,
    string Interpretation,
    IReadOnlyList<string> Limits,
    IReadOnlyList<string> Dependencies,
    bool Essential,
    string? ErrorCode);

public sealed record DiagnosticReport(
    string SchemaVersion,
    string RunId,
    string ApplicationVersion,
    string ModuleId,
    string ModuleVersion,
    string TimestampUtc,
    string Outcome,
    string Headline,
    string Detail,
    ReportStatusCounts Summary,
    EnvironmentReport Environment,
    IReadOnlyList<ProbeReport> Probes);

public sealed record ExportRedaction(string Mode, IReadOnlyList<string> RedactedTypes);

public sealed record ExportedDiagnosticReport(
    string SchemaVersion,
    string RunId,
    string ApplicationVersion,
    string ModuleId,
    string ModuleVersion,
    string TimestampUtc,
    string Outcome,
    string Headline,
    string Detail,
    ReportStatusCounts Summary,
    EnvironmentReport Environment,
    IReadOnlyList<ProbeReport> Probes,
    ExportRedaction Redaction);

public sealed record ReportHistoryEntry(
    string RunId,
    string ModuleId,
    string ModuleVersion,
    string TimestampUtc,
    string Outcome,
    string Headline,
    int Success,
    int Failure,
    int Warning,
    int Indeterminate,
    int NotTested,
    long DurationMilliseconds);

public sealed record ReportHistoryDocument(
    string SchemaVersion,
    IReadOnlyList<ReportHistoryEntry> Runs);
