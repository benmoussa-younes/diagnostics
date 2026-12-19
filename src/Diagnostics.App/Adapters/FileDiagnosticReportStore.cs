// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Text;
using Core.Mvp.Models;
using Core.Platform;
using Core.Results;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Reports;

namespace Diagnostics.App.Adapters;

internal sealed class FileDiagnosticReportStore : IReportStore
{
    public const int MaxRuns = 50;

    public const int RetentionDays = 30;

    private const long MaxReadBytes = 4 * 1024 * 1024;

    private readonly string _stateDirectory;
    private readonly IAtomicFileWriterFactory _atomicFiles;
    private readonly IDiagnosticsClock _clock;

    public FileDiagnosticReportStore(
        string stateDirectory,
        IAtomicFileWriterFactory atomicFiles,
        IDiagnosticsClock clock)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateDirectory);
        ArgumentNullException.ThrowIfNull(atomicFiles);
        ArgumentNullException.ThrowIfNull(clock);

        _stateDirectory = stateDirectory;
        _atomicFiles = atomicFiles;
        _clock = clock;
    }

    private string ReportsDirectory => Path.Combine(_stateDirectory, "reports");

    private string HistoryPath => Path.Combine(_stateDirectory, "history.json");

    public async Task<Result<string>> SaveLocalAsync(
        DiagnosticReport report,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);

        if (!DiagnosticReportBuilder.IsSafeRunId(report.RunId))
        {
            return Result<string>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportUnwritable,
                "The report run identifier is invalid."));
        }

        var path = Path.Combine(ReportsDirectory, report.RunId + ".json");
        var written = await WriteAsync(
            path,
            ReportsDirectory,
            DiagnosticReportSerializer.Serialize(report),
            DiagnosticErrorCodes.ReportUnwritable,
            cancellationToken).ConfigureAwait(false);

        if (written.IsFailure)
        {
            return written;
        }

        var existing = ReadHistory();
        var entries = new List<ReportHistoryEntry>(existing.Length + 1)
        {
            ToEntry(report),
        };

        foreach (var entry in existing)
        {
            if (!string.Equals(entry.RunId, report.RunId, StringComparison.Ordinal) && DiagnosticReportBuilder.IsSafeRunId(entry.RunId))
            {
                entries.Add(entry);
            }
        }

        var cutoff = _clock.UtcNow.ToUniversalTime().AddDays(-RetentionDays);
        var kept = entries
            .Where(entry => IsFresh(entry, cutoff))
            .Take(MaxRuns)
            .ToArray();

        if (kept.All(entry => !string.Equals(entry.RunId, report.RunId, StringComparison.Ordinal)))
        {
            TryDeletePath(path);
            return Result<string>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportUnwritable,
                "The report is older than the history retention window."));
        }

        var removed = existing
            .Where(entry => kept.All(item => !string.Equals(item.RunId, entry.RunId, StringComparison.Ordinal)))
            .ToArray();
        var savedIndex = await SaveHistoryAsync(kept, cancellationToken).ConfigureAwait(false);

        if (savedIndex.IsFailure)
        {
            return Result<string>.Failure(savedIndex.Error);
        }

        foreach (var entry in removed)
        {
            TryDeleteRun(entry.RunId);
        }

        return Result<string>.Success(path);
    }

    public Task<Result<string>> SaveExportAsync(
        string destinationPath,
        ExportedDiagnosticReport report,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        ArgumentNullException.ThrowIfNull(report);

        if (destinationPath.Contains('\0'))
        {
            return Task.FromResult(Result<string>.Failure(new CoreError(
                DiagnosticErrorCodes.ExportFailed,
                "The export path is invalid.")));
        }

        var path = Path.GetFullPath(destinationPath);
        var directory = Path.GetDirectoryName(path) ?? string.Empty;
        return WriteAsync(
            path,
            directory,
            DiagnosticReportSerializer.Serialize(report),
            DiagnosticErrorCodes.ExportFailed,
            cancellationToken);
    }

    public Task<Result<IReadOnlyList<ReportHistoryEntry>>> ListHistoryAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entries = ReadHistory();
        return Task.FromResult(Result<IReadOnlyList<ReportHistoryEntry>>.Success(entries));
    }

    public Task<Result<DiagnosticReport>> LoadRunAsync(
        string runId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!DiagnosticReportBuilder.IsSafeRunId(runId))
        {
            return Task.FromResult(Result<DiagnosticReport>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportInvalid,
                "The run identifier is invalid.")));
        }

        var path = Path.Combine(ReportsDirectory, runId + ".json");
        var text = ReadBounded(path);

        if (text is null)
        {
            return Task.FromResult(Result<DiagnosticReport>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportInvalid,
                "The run report is missing or unreadable.")));
        }

        return Task.FromResult(DiagnosticReportSerializer.Deserialize(text));
    }

    public async Task<Result<Unit>> ClearHistoryAsync(CancellationToken cancellationToken = default)
    {
        var entries = ReadHistory();
        var saved = await SaveHistoryAsync([], cancellationToken).ConfigureAwait(false);

        if (saved.IsFailure)
        {
            return saved;
        }

        foreach (var entry in entries)
        {
            TryDeleteRun(entry.RunId);
        }

        return Result<Unit>.Success(Unit.Value);
    }

    private async Task<Result<string>> WriteAsync(
        string path,
        string directory,
        string json,
        string failureCode,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            if (directory.Length > 0)
            {
                _atomicFiles.EnsureDirectory(directory, ownerOnly: true);
            }

            var created = _atomicFiles.Create(path, new AtomicFileOptions { OwnerOnly = true });

            if (created.TryGetError(out _))
            {
                return Result<string>.Failure(new CoreError(
                    failureCode,
                    $"The JSON file could not be created: '{path}'."));
            }

            using var writer = created.Value;
            var bytes = Encoding.UTF8.GetBytes(json);
            await writer.Stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            var committed = writer.Commit();

            return committed.IsSuccess
                ? Result<string>.Success(path)
                : Result<string>.Failure(new CoreError(
                    failureCode,
                    $"The JSON file could not be saved: '{path}'."));
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return Result<string>.Failure(new CoreError(
                failureCode,
                $"The JSON file could not be saved: '{path}'."));
        }
    }

    private async Task<Result<Unit>> SaveHistoryAsync(
        IReadOnlyList<ReportHistoryEntry> entries,
        CancellationToken cancellationToken)
    {
        var document = new ReportHistoryDocument(ReportSchema.CurrentVersion, entries);
        var written = await WriteAsync(
            HistoryPath,
            _stateDirectory,
            DiagnosticReportSerializer.SerializeHistory(document),
            DiagnosticErrorCodes.ReportUnwritable,
            cancellationToken).ConfigureAwait(false);

        return written.IsSuccess
            ? Result<Unit>.Success(Unit.Value)
            : Result<Unit>.Failure(written.Error);
    }

    private ReportHistoryEntry[] ReadHistory()
    {
        var text = ReadBounded(HistoryPath);

        if (text is null)
        {
            return [];
        }

        var document = DiagnosticReportSerializer.DeserializeHistory(text);

        return document.IsFailure
            ? []
            : document.Value.Runs
                .Where(entry => DiagnosticReportBuilder.IsSafeRunId(entry.RunId))
                .ToArray();
    }

    private void TryDeleteRun(string runId)
    {
        if (!DiagnosticReportBuilder.IsSafeRunId(runId))
        {
            return;
        }

        TryDeletePath(Path.Combine(ReportsDirectory, runId + ".json"));
    }

    private static void TryDeletePath(string path)
    {
        try
        {
            if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static ReportHistoryEntry ToEntry(DiagnosticReport report) =>
        new(
            report.RunId,
            report.ModuleId,
            report.ModuleVersion,
            report.TimestampUtc,
            report.Outcome,
            report.Headline,
            report.Summary.Success,
            report.Summary.Failure,
            report.Summary.Warning,
            report.Summary.Indeterminate,
            report.Summary.NotTested,
            report.Probes.Sum(probe => probe.DurationMilliseconds));

    private static bool IsFresh(ReportHistoryEntry entry, DateTimeOffset cutoff)
    {
        return DateTimeOffset.TryParse(
            entry.TimestampUtc,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var timestamp)
                ? timestamp >= cutoff
                : false;
    }

    private static string? ReadBounded(string path)
    {
        try
        {
            var file = new FileInfo(path);

            if (!file.Exists || file.Length < 0 || file.Length > MaxReadBytes)
            {
                return null;
            }

            return File.ReadAllText(path);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }
}
