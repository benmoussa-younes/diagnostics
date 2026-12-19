// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;
using Core.Results;
using Diagnostics.Core.Contracts;

namespace Diagnostics.Core.Reports;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(DiagnosticReport))]
[JsonSerializable(typeof(ExportedDiagnosticReport))]
[JsonSerializable(typeof(ReportHistoryDocument))]
[JsonSerializable(typeof(DiagnosticTargets))]
public sealed partial class DiagnosticsJsonContext : JsonSerializerContext;

public static class DiagnosticReportSerializer
{
    public const int MaxJsonCharacters = 4_000_000;

    public static string Serialize(DiagnosticReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return JsonSerializer.Serialize(report, DiagnosticsJsonContext.Default.DiagnosticReport);
    }

    public static string Serialize(ExportedDiagnosticReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        return JsonSerializer.Serialize(report, DiagnosticsJsonContext.Default.ExportedDiagnosticReport);
    }

    public static string SerializeHistory(ReportHistoryDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return JsonSerializer.Serialize(document, DiagnosticsJsonContext.Default.ReportHistoryDocument);
    }

    public static Result<ReportHistoryDocument> DeserializeHistory(string json)
    {
        if (!IsReadable(json))
        {
            return Result<ReportHistoryDocument>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportInvalid,
                "The history JSON is missing or too large."));
        }

        try
        {
            var document = JsonSerializer.Deserialize(json, DiagnosticsJsonContext.Default.ReportHistoryDocument);

            if (document is null || document.Runs is null)
            {
                return Result<ReportHistoryDocument>.Failure(new CoreError(
                    DiagnosticErrorCodes.ReportInvalid,
                    "The history JSON is empty."));
            }

            return Result<ReportHistoryDocument>.Success(document);
        }
        catch (JsonException)
        {
            return Result<ReportHistoryDocument>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportInvalid,
                "The history JSON is unreadable."));
        }
        catch (NotSupportedException)
        {
            return Result<ReportHistoryDocument>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportInvalid,
                "The history JSON uses an unsupported format."));
        }
    }

    public static Result<DiagnosticReport> Deserialize(string json)
    {
        if (!IsReadable(json))
        {
            return Result<DiagnosticReport>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportInvalid,
                "The JSON report is missing or too large."));
        }

        try
        {
            var report = JsonSerializer.Deserialize(json, DiagnosticsJsonContext.Default.DiagnosticReport);

            if (report is null)
            {
                return Result<DiagnosticReport>.Failure(new CoreError(
                    DiagnosticErrorCodes.ReportInvalid,
                    "The JSON report is empty."));
            }

            return ValidateSchema(report.SchemaVersion)
                ? Result<DiagnosticReport>.Success(report)
                : Result<DiagnosticReport>.Failure(UnsupportedSchema(report.SchemaVersion));
        }
        catch (JsonException)
        {
            return Result<DiagnosticReport>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportInvalid,
                "The JSON report is unreadable."));
        }
        catch (NotSupportedException)
        {
            return Result<DiagnosticReport>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportInvalid,
                "The JSON report uses an unsupported format."));
        }
    }

    public static Result<ExportedDiagnosticReport> DeserializeExport(string json)
    {
        if (!IsReadable(json))
        {
            return Result<ExportedDiagnosticReport>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportInvalid,
                "The exported JSON report is missing or too large."));
        }

        try
        {
            var report = JsonSerializer.Deserialize(json, DiagnosticsJsonContext.Default.ExportedDiagnosticReport);

            if (report is null)
            {
                return Result<ExportedDiagnosticReport>.Failure(new CoreError(
                    DiagnosticErrorCodes.ReportInvalid,
                    "The exported JSON report is empty."));
            }

            return ValidateSchema(report.SchemaVersion)
                ? Result<ExportedDiagnosticReport>.Success(report)
                : Result<ExportedDiagnosticReport>.Failure(UnsupportedSchema(report.SchemaVersion));
        }
        catch (JsonException)
        {
            return Result<ExportedDiagnosticReport>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportInvalid,
                "The exported JSON report is unreadable."));
        }
        catch (NotSupportedException)
        {
            return Result<ExportedDiagnosticReport>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportInvalid,
                "The exported JSON report uses an unsupported format."));
        }
    }

    private static bool IsReadable(string? json) =>
        !string.IsNullOrWhiteSpace(json) && json.Length <= MaxJsonCharacters;

    private static bool ValidateSchema(string? schemaVersion) =>
        string.Equals(schemaVersion, ReportSchema.CurrentVersion, StringComparison.Ordinal);

    private static CoreError UnsupportedSchema(string? schemaVersion) =>
        new(
            DiagnosticErrorCodes.ReportSchemaUnsupported,
            $"Schema version '{schemaVersion}' is not supported.");
}
