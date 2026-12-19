// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Presentation;
using Diagnostics.Core.Reports;
using Diagnostics.Core.Tests.Fakes;

namespace Diagnostics.Core.Tests;

public sealed class PresenterTests
{
    [Fact]
    public async Task The_catalog_presenter_lists_modules_and_selection_is_generic()
    {
        var registry = RegistryWithExtraModule(out _);
        var session = new DiagnosticSession();
        var view = new FakeCatalogView();
        await using var presenter = new CatalogPresenter(view, registry, session);

        await presenter.InitializeAsync();

        Assert.Equal(2, view.Snapshot!.Modules.Count);
        Assert.Equal("network", view.Snapshot.SelectedModuleId);

        view.RequestModule("extra");

        Assert.Equal("extra", session.SelectedModuleId);
        Assert.Equal("extra", view.Snapshot.SelectedModuleId);
    }

    [Fact]
    public async Task The_catalog_presenter_exposes_module_probes_permissions_and_sensitive_data()
    {
        var registry = new ModuleRegistry();
        var module = TestProbes.NetworkModule(new MockLinkReader(), new MockDnsResolver(), new MockHttpsClient());
        Assert.True(registry.Register(module).IsSuccess);
        var session = new DiagnosticSession();
        var view = new FakeCatalogView();
        await using var presenter = new CatalogPresenter(view, registry, session);

        await presenter.InitializeAsync();

        var item = Assert.Single(view.Snapshot!.Modules);
        Assert.Equal("network", item.Id);
        Assert.Equal("0.1.0", item.Version);
        Assert.Equal("Network", item.DisplayName);
        Assert.Equal(3, item.Probes.Count);
        Assert.Contains("network.observe", item.Permissions);
        Assert.Contains("process.execute.nmcli", item.Permissions);
        Assert.Contains("SSID", item.SensitiveData);
        Assert.Contains("MAC address", item.SensitiveData);
        Assert.Contains("Public IP address", item.SensitiveData);
        Assert.Contains("Selected DNS servers", item.SensitiveData);
        Assert.Contains(item.Probes, probe => probe.Id == "network.dns" && probe.Dependencies.SequenceEqual(["network.link"]));
    }

    [Fact]
    public async Task The_summary_presenter_loads_targets_and_runs_the_engine()
    {
        var registry = RegistryWithExtraModule(out var module);
        var session = new DiagnosticSession();
        var view = new FakeSummaryView();
        var settings = new MockSettingsStore { Stored = new DiagnosticTargets("localhost", "https://localhost/") };
        var engine = new MockEngine((request, _) => Task.FromResult(Result<DiagnosticRunResult>.Success(BuildRun(request, module))));
        var reportStore = new MockReportStore();
        var builder = new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0");
        var clock = new FakeClock();
        await using var presenter = new SummaryPresenter(view, registry, engine, session, settings, builder, reportStore, clock);

        await presenter.InitializeAsync();

        Assert.Equal(1, settings.LoadCount);
        Assert.Equal("localhost", view.Targets!.DnsHost);
        Assert.False(view.Snapshot!.IsRunning);
        Assert.True(view.Snapshot.CanRun);

        await presenter.RunAsync(new DiagnosticTargets(" localhost ", "https://localhost/"));

        Assert.Equal(1, engine.CallCount);
        Assert.Equal("localhost", settings.Saves[0].DnsHost);
        Assert.Equal(1, reportStore.LocalSaveCount);
        Assert.Equal(DiagnosticSummaryCalculator.OutcomeSuccess, view.Snapshot!.Summary.Outcome);
        Assert.Equal(3, view.Snapshot.Summary.Counts.Success);
        Assert.True(view.Snapshot.HasReport);
        Assert.Contains("\"schemaVersion\": \"0.1.0\"", DiagnosticReportSerializer.Serialize(session.CurrentReport!), StringComparison.Ordinal);
        Assert.Single(session.History);
        Assert.Contains("Local report saved", view.Snapshot.StatusMessage, StringComparison.Ordinal);
        Assert.False(presenter.IsBusy);
        Assert.Contains(true, view.BusyHistory);
        Assert.Contains(false, view.BusyHistory);
    }

    [Fact]
    public async Task The_summary_presenter_rejects_a_hostile_target_before_calling_the_engine()
    {
        var registry = RegistryWithExtraModule(out var module);
        var session = new DiagnosticSession();
        var view = new FakeSummaryView();
        var settings = new MockSettingsStore();
        var engine = new MockEngine((request, _) => Task.FromResult(Result<DiagnosticRunResult>.Success(BuildRun(request, module))));
        var reportStore = new MockReportStore();
        var builder = new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0");
        await using var presenter = new SummaryPresenter(view, registry, engine, session, settings, builder, reportStore, new FakeClock());
        await presenter.InitializeAsync();

        await presenter.RunAsync(new DiagnosticTargets("localhost;rm", "https://localhost/"));

        Assert.Equal(0, engine.CallCount);
        Assert.NotNull(view.Error);
        Assert.Equal(DiagnosticErrorCodes.TargetInvalid, view.Error!.Code);
        Assert.NotNull(view.Snapshot!.ValidationError);
        Assert.Equal(0, reportStore.LocalSaveCount);
    }

    [Fact]
    public async Task The_summary_presenter_forwards_cancellation_and_restores_a_usable_state()
    {
        var registry = RegistryWithExtraModule(out var module);
        var session = new DiagnosticSession();
        var view = new FakeSummaryView();
        var settings = new MockSettingsStore();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var engine = new MockEngine(async (request, token) =>
        {
            started.TrySetResult();
            var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            await using (token.Register(() => cancelled.TrySetResult()))
            {
                await cancelled.Task;
            }

            return Result<DiagnosticRunResult>.Success(BuildRun(request, module, cancelled: true));
        });
        var builder = new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0");
        await using var presenter = new SummaryPresenter(view, registry, engine, session, settings, builder, new MockReportStore(), new FakeClock());
        await presenter.InitializeAsync();

        var running = presenter.RunAsync(new DiagnosticTargets("localhost", "https://localhost/"));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        presenter.Cancel();
        await running.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.True(engine.LastToken.IsCancellationRequested);
        Assert.False(presenter.IsBusy);
        Assert.False(view.Snapshot!.IsRunning);
        Assert.True(view.Snapshot.CanRun);
        Assert.False(view.Snapshot.CanCancel);
        Assert.False(view.BusyHistory[^1]);
        Assert.Equal(DiagnosticStatus.Indeterminate.ToLabel(), view.Snapshot.Probes[1].StatusLabel);
        Assert.Equal(DiagnosticStatus.NotTested.ToLabel(), view.Snapshot.Probes[2].StatusLabel);
    }

    [Fact]
    public async Task The_summary_presenter_clears_the_previous_report_while_a_new_run_is_running()
    {
        var registry = RegistryWithExtraModule(out var module);
        var session = new DiagnosticSession();
        var view = new FakeSummaryView();
        var settings = new MockSettingsStore { Stored = new DiagnosticTargets("localhost", "https://localhost/") };
        var builder = new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0");
        var previousRun = BuildRun(
            new DiagnosticRunRequest(module.Descriptor.Id, settings.Stored),
            module);
        session.SetReport(await builder.BuildAsync(previousRun));
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var engine = new MockEngine(async (request, token) =>
        {
            started.TrySetResult();
            var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            await using (token.Register(() => cancelled.TrySetResult()))
            {
                await cancelled.Task;
            }

            return Result<DiagnosticRunResult>.Success(BuildRun(request, module, cancelled: true));
        });
        await using var presenter = new SummaryPresenter(
            view,
            registry,
            engine,
            session,
            settings,
            builder,
            new MockReportStore(),
            new FakeClock());
        await presenter.InitializeAsync();

        var running = presenter.RunAsync(new DiagnosticTargets("localhost", "https://localhost/"));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Null(session.CurrentReport);
        Assert.True(view.Snapshot!.IsRunning);
        Assert.False(view.Snapshot.IsHistorical);
        Assert.False(view.Snapshot.CanRun);
        Assert.True(view.Snapshot.CanCancel);
        Assert.Equal("Diagnostic running", view.Snapshot.Summary.Headline);
        Assert.Equal("Measurements are in progress.", view.Snapshot.Summary.Detail);
        Assert.All(view.Snapshot.Probes, probe => Assert.Equal("Pending", probe.StatusLabel));

        presenter.Cancel();
        await running.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task The_detail_presenter_shows_the_selected_probe_result_and_sensitive_flags()
    {
        var registry = RegistryWithExtraModule(out var module);
        var session = new DiagnosticSession();
        var view = new FakeDetailView();
        session.SelectModule("network");
        var run = BuildRun(new DiagnosticRunRequest("network", DiagnosticTargets.Default), module, withSensitive: true);
        var report = await new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0").BuildAsync(run);
        session.SetRun(run);
        session.SetReport(report);
        await using var presenter = new DetailPresenter(view, registry, session);

        await presenter.InitializeAsync();

        Assert.Null(session.SelectedProbeId);
        Assert.Equal("Select a probe to see details.", view.Snapshot!.PlaceholderMessage);

        session.SelectProbe("network.link");

        Assert.Equal("network.link", view.Snapshot!.ProbeId);
        Assert.Equal("Success", view.Snapshot.StatusLabel);
        Assert.Contains(view.Snapshot.Metrics, metric => metric.IsSensitive && metric.Value == "SecretWifi");

        session.SelectProbe("network.dns");

        Assert.Equal("network.dns", view.Snapshot!.ProbeId);
        Assert.Equal("localhost", view.Snapshot.Target);
    }

    [Fact]
    public async Task The_report_presenter_exports_a_masked_report_through_the_file_picker()
    {
        var registry = RegistryWithExtraModule(out var module);
        var session = new DiagnosticSession();
        var run = BuildRun(new DiagnosticRunRequest("network", DiagnosticTargets.Default), module, withSensitive: true);
        session.SetRun(run);
        var report = await new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0").BuildAsync(run);
        session.SetReport(report);
        var view = new FakeReportView();
        var picker = new MockFilePicker { SavePath = "/tmp/exported-masked.json" };
        var store = new MockReportStore();
        await using var presenter = new ReportPresenter(view, session, new ReportMasker(), picker, store, new FakeClock());

        await presenter.InitializeAsync();
        Assert.True(view.Snapshot!.HasReport);
        Assert.Contains("SecretWifi", view.Snapshot.LocalJson, StringComparison.Ordinal);

        await presenter.ExportAsync();

        Assert.Equal(1, picker.SaveCallCount);
        Assert.Equal("Export masked report", picker.LastSaveOptions!.Title);
        Assert.Equal(1, store.ExportSaveCount);
        Assert.Equal("/tmp/exported-masked.json", store.Exports[0].Path);
        var exportedJson = DiagnosticReportSerializer.Serialize(store.Exports[0].Report);
        Assert.DoesNotContain("SecretWifi", exportedJson, StringComparison.Ordinal);
        Assert.DoesNotContain("AA:BB:CC:DD:EE:FF", exportedJson, StringComparison.Ordinal);
        Assert.Contains("exported", view.Snapshot.ExportStatus, StringComparison.Ordinal);
        Assert.Equal(
            ["SSID", "MAC address", "Public IP", "Selected DNS servers"],
            view.Snapshot.RedactedLabels);
    }

    [Fact]
    public async Task A_cancelled_export_does_not_write_any_file()
    {
        var registry = RegistryWithExtraModule(out var module);
        var session = new DiagnosticSession();
        var run = BuildRun(new DiagnosticRunRequest("network", DiagnosticTargets.Default), module);
        session.SetRun(run);
        var report = await new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0").BuildAsync(run);
        session.SetReport(report);
        var view = new FakeReportView();
        var picker = new MockFilePicker { SavePath = null };
        var store = new MockReportStore();
        await using var presenter = new ReportPresenter(view, session, new ReportMasker(), picker, store, new FakeClock());
        await presenter.InitializeAsync();

        await presenter.ExportAsync();

        Assert.Equal(1, picker.SaveCallCount);
        Assert.Equal(0, store.ExportSaveCount);
        Assert.Equal("Export cancelled.", view.Snapshot!.ExportStatus);
    }

    [Fact]
    public async Task The_summary_presenter_loads_the_latest_historical_run_read_only_on_start()
    {
        var registry = RegistryWithExtraModule(out var module);
        var run = BuildRun(new DiagnosticRunRequest("network", DiagnosticTargets.Default), module, withSensitive: true);
        var report = await new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0").BuildAsync(run);
        var store = new MockReportStore();
        store.Runs[report.RunId] = report;
        store.HistoryEntries.Add(new ReportHistoryEntry(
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
            30));
        var session = new DiagnosticSession();
        var view = new FakeSummaryView();
        await using var presenter = new SummaryPresenter(
            view,
            registry,
            new MockEngine(),
            session,
            new MockSettingsStore(),
            new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0"),
            store,
            new FakeClock());
        await presenter.InitializeAsync();

        Assert.True(view.Snapshot!.HasReport);
        Assert.True(view.Snapshot.IsHistorical);
        Assert.Equal(report.RunId, session.CurrentReport!.RunId);
        Assert.Null(session.SelectedProbeId);
        Assert.All(view.Snapshot.Probes, probe => Assert.False(probe.IsSelected));
        Assert.Single(session.History);
        Assert.Equal("Executed probes succeeded", view.Snapshot.Summary.Headline);
        Assert.All(view.Snapshot.Probes, probe => Assert.Equal("Success", probe.StatusLabel));
    }

    [Fact]
    public async Task The_summary_presenter_reports_an_engine_failure_without_saving_a_report()
    {
        var registry = RegistryWithExtraModule(out _);
        var session = new DiagnosticSession();
        var view = new FakeSummaryView();
        var engine = new MockEngine((_, _) => Task.FromResult(Result<DiagnosticRunResult>.Failure(
            new CoreError(DiagnosticErrorCodes.ModuleUnknown, "module absent"))));
        var store = new MockReportStore();
        await using var presenter = new SummaryPresenter(
            view,
            registry,
            engine,
            session,
            new MockSettingsStore(),
            new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0"),
            store,
            new FakeClock());
        await presenter.InitializeAsync();

        await presenter.RunAsync(new DiagnosticTargets("localhost", "https://localhost/"));

        Assert.NotNull(view.Error);
        Assert.Equal(DiagnosticErrorCodes.ModuleUnknown, view.Error!.Code);
        Assert.Contains("module absent", view.Snapshot!.StatusMessage, StringComparison.Ordinal);
        Assert.Equal(0, store.LocalSaveCount);
        Assert.Null(session.CurrentRun);
    }

    [Fact]
    public async Task The_summary_presenter_reports_a_local_report_write_failure_and_keeps_the_result()
    {
        var registry = RegistryWithExtraModule(out var module);
        var session = new DiagnosticSession();
        var view = new FakeSummaryView();
        var engine = new MockEngine((request, _) => Task.FromResult(Result<DiagnosticRunResult>.Success(BuildRun(request, module))));
        var store = new MockReportStore
        {
            LocalResult = Result<string>.Failure(new CoreError(
                DiagnosticErrorCodes.ReportUnwritable,
                "local report not saved")),
        };
        await using var presenter = new SummaryPresenter(
            view,
            registry,
            engine,
            session,
            new MockSettingsStore(),
            new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0"),
            store,
            new FakeClock());
        await presenter.InitializeAsync();

        await presenter.RunAsync(new DiagnosticTargets("localhost", "https://localhost/"));

        Assert.Equal(3, view.Snapshot!.Summary.Counts.Success);
        Assert.Contains("not saved", view.Snapshot.StatusMessage, StringComparison.Ordinal);
        Assert.Equal(1, store.LocalSaveCount);
    }

    [Fact]
    public async Task The_report_presenter_reports_an_export_write_failure()
    {
        var registry = RegistryWithExtraModule(out var module);
        var session = new DiagnosticSession();
        var run = BuildRun(new DiagnosticRunRequest("network", DiagnosticTargets.Default), module);
        session.SetRun(run);
        var report = await new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0").BuildAsync(run);
        session.SetReport(report);
        var view = new FakeReportView();
        var store = new MockReportStore
        {
            ExportResult = Result<string>.Failure(new CoreError(
                DiagnosticErrorCodes.ExportFailed,
                "write refused")),
        };
        await using var presenter = new ReportPresenter(
            view,
            session,
            new ReportMasker(),
            new MockFilePicker { SavePath = "/tmp/refused.json" },
            store,
            new FakeClock());
        await presenter.InitializeAsync();

        await presenter.ExportAsync();

        Assert.Contains("write refused", view.Snapshot!.ExportStatus, StringComparison.Ordinal);
        Assert.Equal(1, store.ExportSaveCount);
        Assert.Null(session.CurrentExport);
    }

    [Fact]
    public async Task An_export_without_a_report_does_not_open_the_picker()
    {
        var registry = RegistryWithExtraModule(out _);
        var session = new DiagnosticSession();
        var view = new FakeReportView();
        var picker = new MockFilePicker { SavePath = "/tmp/never.json" };
        var store = new MockReportStore();
        await using var presenter = new ReportPresenter(view, session, new ReportMasker(), picker, store, new FakeClock());
        await presenter.InitializeAsync();

        await presenter.ExportAsync();

        Assert.False(view.Snapshot!.HasReport);
        Assert.Equal(0, picker.SaveCallCount);
        Assert.Equal(0, store.ExportSaveCount);
        Assert.Contains("No local report", view.Snapshot.ExportStatus, StringComparison.Ordinal);
    }

    private static ModuleRegistry RegistryWithExtraModule(out IDiagnosticModule module)
    {
        var registry = new ModuleRegistry();
        module = TestProbes.NetworkModule(new MockLinkReader(), new MockDnsResolver(), new MockHttpsClient());
        Assert.True(registry.Register(module).IsSuccess);
        var extra = new TestModule(
            "extra",
            "0.2.0",
            [new MockProbe(TestProbes.Descriptor("extra.probe"))],
            permissions: ["extra.read"]);
        Assert.True(registry.Register(extra).IsSuccess);
        return registry;
    }

    private static DiagnosticRunResult BuildRun(
        DiagnosticRunRequest request,
        IDiagnosticModule module,
        bool cancelled = false,
        bool withSensitive = false)
    {
        var probes = new List<ProbeRunResult>();
        var index = 0;

        foreach (var descriptor in module.Descriptor.Probes)
        {
            DiagnosticStatus status;
            string target = descriptor.Id;
            IReadOnlyList<MetricItem> metrics = [new MetricItem("Measurement", "ok")];
            IReadOnlyList<EvidenceItem> evidence = [new EvidenceItem("Proof", "ok")];
            string summary = "Measurement succeeded.";
            string? errorCode = null;

            if (cancelled && index == 1)
            {
                status = DiagnosticStatus.Indeterminate;
                summary = "Measurement interrupted.";
                errorCode = DiagnosticErrorCodes.ProbeCancelled;
            }
            else if (cancelled && index == 2)
            {
                status = DiagnosticStatus.NotTested;
                summary = "Not executed.";
                errorCode = DiagnosticErrorCodes.NotExecuted;
            }
            else
            {
                status = DiagnosticStatus.Success;
            }

            if (withSensitive && descriptor.Id == "network.link")
            {
                metrics =
                [
                    new MetricItem("SSID", "SecretWifi", SensitiveDataType.Ssid),
                    new MetricItem("MAC address", "AA:BB:CC:DD:EE:FF", SensitiveDataType.MacAddress),
                    new MetricItem("Selected DNS servers", "192.168.1.10", SensitiveDataType.DnsServers),
                ];
                target = "wlan0";
            }
            else if (withSensitive && descriptor.Id == "network.dns")
            {
                target = "localhost";
                evidence = [new EvidenceItem("IPv4 address", "203.0.113.42", SensitiveDataType.PublicIp)];
            }
            else if (descriptor.Id == "network.dns")
            {
                target = "localhost";
            }

            probes.Add(new ProbeRunResult(
                descriptor,
                new ProbeResult(
                    ProbeResult.CurrentResultVersion,
                    descriptor.Id,
                    status,
                    target,
                    10 + index,
                    new ProbeMeasurement(summary, metrics),
                    evidence,
                    "Test interpretation.",
                    ["Test limit."],
                    errorCode)));
            index++;
        }

        var summaryValue = DiagnosticSummaryCalculator.Calculate(probes);
        return new DiagnosticRunResult(
            module.Descriptor.Id,
            module.Descriptor.Version,
            probes,
            summaryValue,
            request.Targets,
            new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 19, 10, 0, 1, TimeSpan.Zero),
            cancelled);
    }
}
