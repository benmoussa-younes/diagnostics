// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Execution;
using Core.Mvp.Models;
using Core.Mvp.Services;
using Core.Results;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Modules.Network;
using Diagnostics.Core.Presentation;
using Diagnostics.Core.Reports;

namespace Diagnostics.IntegrationTests.Support;

internal sealed class ScriptedLinkReader : INetworkManagerLinkReader
{
    private readonly ScenarioFixture _fixture;

    public ScriptedLinkReader(ScenarioFixture fixture)
    {
        _fixture = fixture;
    }

    public int CallCount { get; private set; }

    public Task<Result<LinkObservation>> ReadAsync(CancellationToken cancellationToken)
    {
        CallCount++;

        if (_fixture.Link.Result == "failure")
        {
            return Task.FromResult(Result<LinkObservation>.Failure(new CoreError(
                _fixture.Link.ErrorCode ?? DiagnosticErrorCodes.ToolCommandFailed,
                "test scenario")));
        }

        var observation = _fixture.Link.Observation ?? new ObservationFixture();
        var state = Enum.TryParse<LinkState>(observation.State, ignoreCase: true, out var parsed)
            ? parsed
            : LinkState.Unavailable;
        return Task.FromResult(Result<LinkObservation>.Success(new LinkObservation(
            state,
            observation.InterfaceName,
            observation.InterfaceType,
            observation.ConnectionName,
            observation.Ssid,
            observation.MacAddress,
            observation.DnsServers,
            observation.Note)));
    }
}

internal sealed class ScriptedDnsResolver : IDnsResolver
{
    private readonly ScenarioFixture _fixture;
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ScriptedDnsResolver(ScenarioFixture fixture)
    {
        _fixture = fixture;
    }

    public int CallCount { get; private set; }

    public Task Started => _started.Task;

    public async Task<Result<DnsResolution>> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        CallCount++;
        _started.TrySetResult();

        if (_fixture.Dns.Result == "hang")
        {
            await new TaskCompletionSource().Task.ConfigureAwait(false);
        }

        if (_fixture.Dns.Result == "failure")
        {
            return Result<DnsResolution>.Failure(new CoreError(
                _fixture.Dns.ErrorCode ?? DiagnosticErrorCodes.DnsNotFound,
                "test scenario"));
        }

        return Result<DnsResolution>.Success(new DnsResolution(_fixture.Dns.Addresses));
    }
}

internal sealed class ScriptedHttpsClient : IHttpsClient
{
    private readonly ScenarioFixture _fixture;

    public ScriptedHttpsClient(ScenarioFixture fixture)
    {
        _fixture = fixture;
    }

    public int CallCount { get; private set; }

    public List<Uri> Urls { get; } = [];

    public Task<Result<HttpsResponse>> GetAsync(Uri url, CancellationToken cancellationToken)
    {
        CallCount++;
        Urls.Add(url);

        if (_fixture.Https.Result == "failure")
        {
            return Task.FromResult(Result<HttpsResponse>.Failure(new CoreError(
                _fixture.Https.ErrorCode ?? DiagnosticErrorCodes.HttpsRequestFailed,
                "test scenario")));
        }

        return Task.FromResult(Result<HttpsResponse>.Success(new HttpsResponse(
            _fixture.Https.StatusCode,
            _fixture.Https.ContentType,
            _fixture.Https.BodyBytesRead,
            _fixture.Https.BodyTruncated)));
    }
}

internal sealed class ScriptedProcessRunner : IProcessRunner
{
    private readonly Queue<Func<ProcessRequest, CancellationToken, Task<Result<ProcessResult>>>> _responses = new();

    public List<ProcessRequest> Requests { get; } = [];

    public ScriptedProcessRunner Enqueue(Func<ProcessRequest, CancellationToken, Task<Result<ProcessResult>>> response)
    {
        _responses.Enqueue(response);
        return this;
    }

    public ScriptedProcessRunner EnqueueSuccess(string output, bool truncated = false)
    {
        return Enqueue((_, _) => Task.FromResult(Result<ProcessResult>.Success(
            new ProcessResult(0, output, string.Empty, false, truncated))));
    }

    public ScriptedProcessRunner EnqueueFailure(CoreError error)
    {
        return Enqueue((_, _) => Task.FromResult(Result<ProcessResult>.Failure(error)));
    }

    public Task<Result<ProcessResult>> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);

        if (_responses.Count == 0)
        {
            return Task.FromResult(Result<ProcessResult>.Success(new ProcessResult(0, string.Empty, string.Empty)));
        }

        return _responses.Dequeue()(request, cancellationToken);
    }
}

internal sealed class FixedEnvironment : IEnvironmentInfoProvider
{
    public EnvironmentInfo Info { get; set; } = new("Debian 13", "6.12.0", "1.52.0");

    public Task<EnvironmentInfo> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Info);
}

internal sealed class FakeIntegrationClock : IDiagnosticsClock
{
    private readonly object _gate = new();
    private readonly List<PendingDelay> _pending = [];

    public FakeIntegrationClock(DateTimeOffset? start = null)
    {
        UtcNow = start ?? new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
    }

    public DateTimeOffset UtcNow { get; private set; }

    public int PendingCount
    {
        get
        {
            lock (_gate)
            {
                return _pending.Count;
            }
        }
    }

    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled(cancellationToken);
        }

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = new PendingDelay(UtcNow + delay, completion);

        lock (_gate)
        {
            _pending.Add(pending);
        }

        if (cancellationToken.CanBeCanceled)
        {
            pending.Registration = cancellationToken.Register(() =>
            {
                lock (_gate)
                {
                    _pending.Remove(pending);
                }

                completion.TrySetCanceled(cancellationToken);
            });
        }

        return completion.Task;
    }

    public void Advance(TimeSpan delta)
    {
        List<PendingDelay> due;

        lock (_gate)
        {
            UtcNow = UtcNow.Add(delta);
            due = _pending.Where(item => item.Due <= UtcNow).ToList();

            foreach (var item in due)
            {
                _pending.Remove(item);
            }
        }

        foreach (var item in due)
        {
            item.Registration.Dispose();
            item.Completion.TrySetResult();
        }
    }

    private sealed class PendingDelay(DateTimeOffset due, TaskCompletionSource completion)
    {
        public DateTimeOffset Due { get; } = due;

        public TaskCompletionSource Completion { get; } = completion;

        public CancellationTokenRegistration Registration { get; set; }
    }
}

internal sealed class StubFilePicker : IFilePicker
{
    public string? SavePath { get; set; }

    public SaveFilePickerOptions? LastOptions { get; private set; }

    public ValueTask<IReadOnlyList<string>> OpenFilesAsync(
        FilePickerOptions options,
        CancellationToken cancellationToken = default) =>
        ValueTask.FromResult<IReadOnlyList<string>>([]);

    public ValueTask<string?> SaveFileAsync(
        SaveFilePickerOptions options,
        CancellationToken cancellationToken = default)
    {
        LastOptions = options;
        return ValueTask.FromResult(SavePath);
    }
}

internal sealed class StubCatalogView : ICatalogView
{
    public event Action<string>? ModuleSelected;

    public CatalogSnapshot? Snapshot { get; private set; }

    public void ShowCatalog(CatalogSnapshot snapshot) => Snapshot = snapshot;

    public void SetBusy(bool busy)
    {
    }

    public void ShowError(CoreError error)
    {
    }

    public void RequestModule(string id) => ModuleSelected?.Invoke(id);
}

internal sealed class StubSummaryView : ISummaryView
{
    public event Action<DiagnosticTargets>? RunRequested;

    public event Action? CancelRequested;

    public event Action<string>? ProbeSelected;

    public SummarySnapshot? Snapshot { get; private set; }

    public DiagnosticTargets? Targets { get; private set; }

    public CoreError? Error { get; private set; }

    public void ShowSummary(SummarySnapshot snapshot) => Snapshot = snapshot;

    public void ShowTargets(DiagnosticTargets targets) => Targets = targets;

    public void SetBusy(bool busy)
    {
    }

    public void ShowError(CoreError error) => Error = error;

    public void RequestRun(DiagnosticTargets targets) => RunRequested?.Invoke(targets);

    public void RequestCancel() => CancelRequested?.Invoke();

    public void RequestProbe(string probeId) => ProbeSelected?.Invoke(probeId);
}

internal sealed class StubReportView : IReportView
{
    public event Action? ExportRequested;

    public ReportSnapshot? Snapshot { get; private set; }

    public void ShowReport(ReportSnapshot snapshot) => Snapshot = snapshot;

    public void SetBusy(bool busy)
    {
    }

    public void ShowError(CoreError error)
    {
    }

    public void RequestExport() => ExportRequested?.Invoke();
}

internal sealed class StubDetailView : IDetailView
{
    public DetailSnapshot? Snapshot { get; private set; }

    public void ShowDetail(DetailSnapshot snapshot) => Snapshot = snapshot;

    public void SetBusy(bool busy)
    {
    }

    public void ShowError(CoreError error)
    {
    }
}

internal sealed class StubSettingsStore : IDiagnosticSettingsStore
{
    public DiagnosticTargets Stored { get; set; } = DiagnosticTargets.Default;

    public int SaveCount { get; private set; }

    public DiagnosticTargets Load() => Stored;

    public Result<Unit> Save(DiagnosticTargets targets)
    {
        SaveCount++;
        Stored = targets;
        return Result<Unit>.Success(Unit.Value);
    }
}

internal sealed class StubReportStore : IReportStore
{
    public List<DiagnosticReport> LocalReports { get; } = [];

    public List<(string Path, ExportedDiagnosticReport Report)> Exports { get; } = [];

    public List<ReportHistoryEntry> History { get; } = [];

    public Dictionary<string, DiagnosticReport> Runs { get; } = new(StringComparer.Ordinal);

    public Task<Result<string>> SaveLocalAsync(
        DiagnosticReport report,
        CancellationToken cancellationToken = default)
    {
        LocalReports.Add(report);
        Runs[report.RunId] = report;
        History.RemoveAll(entry => string.Equals(entry.RunId, report.RunId, StringComparison.Ordinal));
        History.Insert(0, new ReportHistoryEntry(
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
        return Task.FromResult(Result<string>.Success("/tmp/local.json"));
    }

    public Task<Result<string>> SaveExportAsync(
        string destinationPath,
        ExportedDiagnosticReport report,
        CancellationToken cancellationToken = default)
    {
        Exports.Add((destinationPath, report));
        return Task.FromResult(Result<string>.Success(destinationPath));
    }

    public Task<Result<IReadOnlyList<ReportHistoryEntry>>> ListHistoryAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<IReadOnlyList<ReportHistoryEntry>>.Success(History.ToArray()));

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
        History.Clear();
        Runs.Clear();
        return Task.FromResult(Result<Unit>.Success(Unit.Value));
    }
}

internal sealed class TempDirectory : IDisposable
{
    public TempDirectory(string prefix)
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"diagnostics-{prefix}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
