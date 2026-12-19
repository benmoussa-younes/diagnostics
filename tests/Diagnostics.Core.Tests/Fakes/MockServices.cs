// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Models;
using Core.Mvp.Services;
using Core.Results;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Modules.Network;
using Diagnostics.Core.Presentation;
using Diagnostics.Core.Reports;

namespace Diagnostics.Core.Tests.Fakes;

internal sealed class MockProbe : IDiagnosticProbe
{
    private readonly Func<ProbeContext, CancellationToken, Task<ProbeOutcome>> _handler;

    public MockProbe(
        ProbeDescriptor descriptor,
        Func<ProbeContext, CancellationToken, Task<ProbeOutcome>>? handler = null)
    {
        Descriptor = descriptor;
        _handler = handler ?? ((_, _) => Task.FromResult(Success(descriptor.Id)));
    }

    public ProbeDescriptor Descriptor { get; }

    public int CallCount { get; private set; }

    public List<string> Calls { get; } = [];

    public CancellationToken LastToken { get; private set; }

    public string ResolveTarget(ProbeContext context) => Descriptor.Title;

    public Task<ProbeOutcome> ExecuteAsync(ProbeContext context, CancellationToken cancellationToken)
    {
        CallCount++;
        Calls.Add(Descriptor.Id);
        LastToken = cancellationToken;
        return _handler(context, cancellationToken);
    }

    public static ProbeOutcome Success(string probeId, string? target = null) =>
        new(
            DiagnosticStatus.Success,
            target ?? $"{probeId}-target",
            new ProbeMeasurement($"{probeId} succeeded.", [new MetricItem("Measurement", "1")]),
            [new EvidenceItem("Proof", "ok")],
            "Test interpretation.",
            ["Test limit."]);
}

internal sealed class MockEngine : IDiagnosticEngine
{
    private readonly Func<DiagnosticRunRequest, CancellationToken, Task<Result<DiagnosticRunResult>>> _handler;

    public MockEngine(Func<DiagnosticRunRequest, CancellationToken, Task<Result<DiagnosticRunResult>>>? handler = null)
    {
        _handler = handler ?? ((request, _) => Task.FromResult(Result<DiagnosticRunResult>.Success(EmptyRun(request))));
    }

    public int CallCount { get; private set; }

    public List<DiagnosticRunRequest> Requests { get; } = [];

    public CancellationToken LastToken { get; private set; }

    public IProgress<ProbeRunProgress>? LastProgress { get; private set; }

    public Task<Result<DiagnosticRunResult>> RunAsync(
        DiagnosticRunRequest request,
        IProgress<ProbeRunProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        CallCount++;
        Requests.Add(request);
        LastProgress = progress;
        LastToken = cancellationToken;
        return _handler(request, cancellationToken);
    }

    public static DiagnosticRunResult EmptyRun(DiagnosticRunRequest request)
    {
        var summary = new DiagnosticSummary(
            DiagnosticStatusCounts.Empty,
            DiagnosticSummaryCalculator.OutcomeIncomplete,
            "Diagnostic incomplete",
            "No probe executed; no conclusion is possible.");
        return new DiagnosticRunResult(
            request.ModuleId,
            "0.1.0",
            [],
            summary,
            request.Targets,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddSeconds(1),
            false);
    }
}

internal sealed class MockSettingsStore : IDiagnosticSettingsStore
{
    public DiagnosticTargets Stored { get; set; } = DiagnosticTargets.Default;

    public int LoadCount { get; private set; }

    public int SaveCount { get; private set; }

    public List<DiagnosticTargets> Saves { get; } = [];

    public Result<Unit> SaveResult { get; set; } = Result<Unit>.Success(Unit.Value);

    public DiagnosticTargets Load()
    {
        LoadCount++;
        return Stored;
    }

    public Result<Unit> Save(DiagnosticTargets targets)
    {
        SaveCount++;
        Saves.Add(targets);
        Stored = targets;
        return SaveResult;
    }
}

internal sealed class MockReportStore : IReportStore
{
    public int LocalSaveCount { get; private set; }

    public List<DiagnosticReport> LocalReports { get; } = [];

    public int ExportSaveCount { get; private set; }

    public List<(string Path, ExportedDiagnosticReport Report)> Exports { get; } = [];

    public Result<string> LocalResult { get; set; } = Result<string>.Success("/tmp/local-report.json");

    public Result<string>? ExportResult { get; set; }

    public List<ReportHistoryEntry> HistoryEntries { get; } = [];

    public Dictionary<string, DiagnosticReport> Runs { get; } = new(StringComparer.Ordinal);

    public int ClearHistoryCount { get; private set; }

    public Result<IReadOnlyList<ReportHistoryEntry>>? ListResult { get; set; }

    public Task<Result<string>> SaveLocalAsync(
        DiagnosticReport report,
        CancellationToken cancellationToken = default)
    {
        LocalSaveCount++;
        LocalReports.Add(report);

        if (LocalResult.IsSuccess)
        {
            Runs[report.RunId] = report;
            HistoryEntries.RemoveAll(entry => string.Equals(entry.RunId, report.RunId, StringComparison.Ordinal));
            HistoryEntries.Insert(0, new ReportHistoryEntry(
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
                report.Probes.Sum(probe => probe.DurationMilliseconds)));
        }

        return Task.FromResult(LocalResult);
    }

    public Task<Result<string>> SaveExportAsync(
        string destinationPath,
        ExportedDiagnosticReport report,
        CancellationToken cancellationToken = default)
    {
        ExportSaveCount++;
        Exports.Add((destinationPath, report));
        return Task.FromResult(ExportResult ?? Result<string>.Success(destinationPath));
    }

    public Task<Result<IReadOnlyList<ReportHistoryEntry>>> ListHistoryAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult(ListResult ?? Result<IReadOnlyList<ReportHistoryEntry>>.Success(HistoryEntries.ToArray()));

    public Task<Result<DiagnosticReport>> LoadRunAsync(
        string runId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Runs.TryGetValue(runId, out var report)
            ? Result<DiagnosticReport>.Success(report)
            : Result<DiagnosticReport>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportInvalid,
                "The run report is missing or unreadable.")));

    public Task<Result<Unit>> ClearHistoryAsync(CancellationToken cancellationToken = default)
    {
        ClearHistoryCount++;
        HistoryEntries.Clear();
        Runs.Clear();
        return Task.FromResult(Result<Unit>.Success(Unit.Value));
    }
}

internal sealed class MockFilePicker : IFilePicker
{
    public SaveFilePickerOptions? LastSaveOptions { get; private set; }

    public int SaveCallCount { get; private set; }

    public string? SavePath { get; set; }

    public ValueTask<IReadOnlyList<string>> OpenFilesAsync(
        FilePickerOptions options,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult<IReadOnlyList<string>>([]);

    public ValueTask<string?> SaveFileAsync(
        SaveFilePickerOptions options,
        CancellationToken cancellationToken = default)
    {
        SaveCallCount++;
        LastSaveOptions = options;
        return ValueTask.FromResult(SavePath);
    }
}

internal sealed class MockLinkReader : INetworkManagerLinkReader
{
    public int CallCount { get; private set; }

    public Result<LinkObservation> Result { get; set; } =
        Result<LinkObservation>.Success(new LinkObservation(
            LinkState.Connected,
            "eth0",
            "ethernet",
            "Wired",
            null,
            null,
            []));

    public CancellationToken LastToken { get; private set; }

    public Task<Result<LinkObservation>> ReadAsync(CancellationToken cancellationToken)
    {
        CallCount++;
        LastToken = cancellationToken;
        return Task.FromResult(Result);
    }
}

internal sealed class MockDnsResolver : IDnsResolver
{
    public int CallCount { get; private set; }

    public List<string> Hosts { get; } = [];

    public Func<string, CancellationToken, Task<Result<DnsResolution>>> Handler { get; set; } =
        (_, _) => Task.FromResult(Result<DnsResolution>.Success(new DnsResolution(["192.168.1.20"])));

    public Task<Result<DnsResolution>> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        CallCount++;
        Hosts.Add(host);
        return Handler(host, cancellationToken);
    }
}

internal sealed class MockHttpsClient : IHttpsClient
{
    public int CallCount { get; private set; }

    public List<Uri> Urls { get; } = [];

    public Func<Uri, CancellationToken, Task<Result<HttpsResponse>>> Handler { get; set; } =
        (_, _) => Task.FromResult(Result<HttpsResponse>.Success(new HttpsResponse(200, "text/plain", 12, false)));

    public Task<Result<HttpsResponse>> GetAsync(Uri url, CancellationToken cancellationToken)
    {
        CallCount++;
        Urls.Add(url);
        return Handler(url, cancellationToken);
    }
}

internal sealed class MockEnvironment : IEnvironmentInfoProvider
{
    public EnvironmentInfo Info { get; set; } = new("Debian 13", "6.12.0", "1.52.0");

    public Task<EnvironmentInfo> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Info);
}

internal sealed class TestModule : IDiagnosticModule
{
    public TestModule(
        string id,
        string version,
        IReadOnlyList<IDiagnosticProbe> probes,
        IReadOnlyList<string>? dependencies = null,
        IReadOnlyList<string>? permissions = null,
        IReadOnlyList<SensitiveDataType>? sensitive = null)
    {
        Probes = probes;
        Descriptor = new ModuleDescriptor(
            id,
            version,
            id,
            "Test module.",
            dependencies ?? [],
            permissions ?? [],
            sensitive ?? [],
            probes.Select(probe => probe.Descriptor).ToArray());
    }

    public ModuleDescriptor Descriptor { get; }

    public IReadOnlyList<IDiagnosticProbe> Probes { get; }
}

internal static class TestProbes
{
    public static ProbeDescriptor Descriptor(
        string id,
        IReadOnlyList<string>? dependencies = null,
        TimeSpan? timeout = null,
        string version = "0.1.0",
        bool essential = true) =>
        new(
            id,
            version,
            id,
            $"Probe {id}",
            dependencies ?? [],
            timeout ?? TimeSpan.FromSeconds(5),
            essential);

    public static NetworkModule NetworkModule(MockLinkReader link, MockDnsResolver dns, MockHttpsClient https) =>
        new(new LinkProbe(link), new DnsProbe(dns), new HttpsProbe(https));

    public static MockLinkReader ConnectedLink(
        string? ssid = null,
        string? mac = null,
        IReadOnlyList<string>? dnsServers = null,
        string interfaceName = "wlan0") =>
        new()
        {
            Result = Result<LinkObservation>.Success(new LinkObservation(
                LinkState.Connected,
                interfaceName,
                "wifi",
                "Home",
                ssid,
                mac,
                dnsServers ?? [])),
        };
}
