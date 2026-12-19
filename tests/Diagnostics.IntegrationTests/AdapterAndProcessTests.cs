// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Execution;
using Core.Platform.Linux;
using Core.Results;
using Diagnostics.App.Adapters;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Modules.Network;
using Diagnostics.Core.Reports;
using Diagnostics.IntegrationTests.Support;

namespace Diagnostics.IntegrationTests;

public sealed class AdapterAndProcessTests
{
    [Fact]
    public void The_nmcli_parser_decodes_escaped_colons_and_rejects_wrong_shapes()
    {
        var parsed = NmcliOutputParser.ParseDeviceStatus("wlan0:wifi:connected:My\\:Wifi\n");

        Assert.True(parsed.IsSuccess);
        var row = Assert.Single(parsed.Value);
        Assert.Equal("wlan0", row.Device);
        Assert.Equal("My:Wifi", row.Connection);
        Assert.True(NmcliOutputParser.ParseDeviceStatus("wlan0:wifi\n").IsFailure);
    }

    [Fact]
    public void The_nmcli_parser_rejects_excessive_output()
    {
        var tooManyLines = string.Concat(Enumerable.Repeat("eth0:ethernet:connected:Wired\n", 300));
        var longLine = new string('a', 1_100);

        Assert.Equal(DiagnosticErrorCodes.ToolOutputExcessive, NmcliOutputParser.ParseDeviceStatus(tooManyLines).Error.Code);
        Assert.Equal(DiagnosticErrorCodes.ToolOutputExcessive, NmcliOutputParser.ParseDeviceStatus(longLine).Error.Code);
    }

    [Fact]
    public async Task The_nmcli_reader_uses_an_argument_vector_and_reads_sensitive_details_on_connected_wifi()
    {
        var runner = new ScriptedProcessRunner()
            .EnqueueSuccess("wlan0:wifi:connected:Home\n")
            .EnqueueSuccess("GENERAL.HWADDR:AA:BB:CC:DD:EE:FF\nIP4.DNS[1]:192.168.1.10\nIP6.DNS[1]:fe80::1\n")
            .EnqueueSuccess("*:Secret\\:Wifi\n :Other\n");
        var reader = new NmcliNetworkManagerLinkReader(runner);

        var result = await reader.ReadAsync(CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(LinkState.Connected, result.Value.State);
        Assert.Equal("Secret:Wifi", result.Value.Ssid);
        Assert.Equal("AA:BB:CC:DD:EE:FF", result.Value.MacAddress);
        Assert.Equal(["192.168.1.10", "fe80::1"], result.Value.DnsServers);
        Assert.Equal(3, runner.Requests.Count);
        Assert.Equal(
            ["-t", "-f", "DEVICE,TYPE,STATE,CONNECTION", "device", "status"],
            runner.Requests[0].Arguments);
        Assert.Equal(["nmcli"], new[] { runner.Requests[0].FileName });
        Assert.True(runner.Requests[0].Timeout <= TimeSpan.FromSeconds(5));
        Assert.True(runner.Requests[0].MaxOutputBytes <= 65_536);
        Assert.Equal(["device", "show", "wlan0"], runner.Requests[1].Arguments.Skip(3).ToArray());
        Assert.Contains("--rescan", runner.Requests[2].Arguments);
        Assert.Equal("no", runner.Requests[2].Arguments[^1]);
    }

    [Fact]
    public async Task The_nmcli_reader_reports_tool_unavailable_timeout_and_truncation_as_distinct_errors()
    {
        var unavailable = new ScriptedProcessRunner().EnqueueFailure(new CoreError(
            CoreErrorCodes.ExecutionNotFound,
            "absent"));
        var timeout = new ScriptedProcessRunner().Enqueue((_, _) => Task.FromResult(Result<ProcessResult>.Success(
            new ProcessResult(-1, string.Empty, string.Empty, TimedOut: true))));
        var truncated = new ScriptedProcessRunner().EnqueueSuccess("wlan0:wifi:connected:Home\n", truncated: true);
        var failed = new ScriptedProcessRunner().Enqueue((_, _) => Task.FromResult(Result<ProcessResult>.Success(
            new ProcessResult(8, string.Empty, "error", false, false))));

        var unavailableResult = await new NmcliNetworkManagerLinkReader(unavailable).ReadAsync(CancellationToken.None);
        var timeoutResult = await new NmcliNetworkManagerLinkReader(timeout).ReadAsync(CancellationToken.None);
        var truncatedResult = await new NmcliNetworkManagerLinkReader(truncated).ReadAsync(CancellationToken.None);
        var failedResult = await new NmcliNetworkManagerLinkReader(failed).ReadAsync(CancellationToken.None);

        Assert.Equal(DiagnosticErrorCodes.ToolUnavailable, unavailableResult.Error.Code);
        Assert.Equal(DiagnosticErrorCodes.ToolTimeout, timeoutResult.Error.Code);
        Assert.Equal(DiagnosticErrorCodes.ToolOutputTruncated, truncatedResult.Error.Code);
        Assert.Equal(DiagnosticErrorCodes.ToolCommandFailed, failedResult.Error.Code);
    }

    [Fact]
    public async Task A_hostile_interface_name_never_reaches_an_optional_nmcli_command()
    {
        var runner = new ScriptedProcessRunner()
            .EnqueueSuccess("eth0;rm -rf /:ethernet:connected:Wired\n");
        var reader = new NmcliNetworkManagerLinkReader(runner);

        var result = await reader.ReadAsync(CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("eth0;rm -rf /", result.Value.InterfaceName);
        Assert.Single(runner.Requests);
        Assert.DoesNotContain(runner.Requests, request => request.Arguments.Contains("eth0;rm -rf /"));
    }

    [Fact]
    public async Task Excessive_raw_nmcli_output_becomes_indeterminate_at_the_probe_boundary()
    {
        var fixture = FixtureLoader.Load("connected");
        var runner = new ScriptedProcessRunner().EnqueueSuccess(new string('a', 1_000_000));
        var probe = new LinkProbe(new NmcliNetworkManagerLinkReader(runner));

        var outcome = await probe.ExecuteAsync(
            new ProbeContext(new DiagnosticTargets(fixture.Targets.DnsHost, fixture.Targets.HttpsUrl)),
            CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Indeterminate, outcome.Status);
        Assert.Equal(DiagnosticErrorCodes.ToolOutputExcessive, outcome.ErrorCode);
    }

    [Fact]
    public async Task Hostile_arguments_are_passed_as_one_argument_without_shell_interpretation()
    {
        var fixture = FixtureLoader.LoadHostile("hostile-arguments");
        var runner = new SystemProcessRunner();
        var marker = Path.Combine(Directory.GetCurrentDirectory(), "should-not-exist");

        if (File.Exists(marker))
        {
            File.Delete(marker);
        }

        foreach (var sample in fixture.ProcessArguments)
        {
            var result = await runner.RunAsync(new ProcessRequest(
                "printf",
                ["%s", sample],
                Timeout: TimeSpan.FromSeconds(5),
                MaxOutputBytes: 4_096));

            Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.Error.Message);
            Assert.Equal(0, result.Value.ExitCode);
            Assert.Equal(sample, result.Value.StandardOutput);
        }

        Assert.False(File.Exists(marker));

        foreach (var hostile in fixture.DnsHosts)
        {
            Assert.True(DiagnosticTargetValidator.ValidateDnsHost(hostile).IsFailure);
        }

        foreach (var url in fixture.HttpsUrls)
        {
            Assert.True(DiagnosticTargetValidator.ValidateHttpsUrl(url).IsFailure);
        }
    }

    [Fact]
    public async Task The_environment_provider_reads_os_kernel_and_nmcli_version_from_available_sources()
    {
        using var temp = new TempDirectory("env");
        var osRelease = Path.Combine(temp.Path, "os-release");
        var kernel = Path.Combine(temp.Path, "kernel");
        File.WriteAllText(osRelease, "PRETTY_NAME=\"Debian GNU/Linux 13 (trixie)\"\nVERSION_ID=\"13\"\n");
        File.WriteAllText(kernel, "6.12.0-test\n");
        var runner = new ScriptedProcessRunner().EnqueueSuccess("nmcli tool, version 1.52.0\n");
        var provider = new SystemEnvironmentInfoProvider(runner, osRelease, kernel);

        var info = await provider.ReadAsync();

        Assert.Equal("Debian GNU/Linux 13 (trixie)", info.DebianVersion);
        Assert.Equal("6.12.0-test", info.KernelVersion);
        Assert.Equal("1.52.0", info.NetworkManagerVersion);
    }

    [Fact]
    public async Task The_environment_provider_returns_nulls_when_sources_are_unavailable()
    {
        using var temp = new TempDirectory("env-missing");
        var runner = new ScriptedProcessRunner().EnqueueFailure(new CoreError(
            CoreErrorCodes.ExecutionNotFound,
            "absent"));
        var provider = new SystemEnvironmentInfoProvider(
            runner,
            Path.Combine(temp.Path, "missing-os-release"),
            Path.Combine(temp.Path, "missing-kernel"));

        var info = await provider.ReadAsync();

        Assert.Null(info.DebianVersion);
        Assert.Null(info.KernelVersion);
        Assert.Null(info.NetworkManagerVersion);
    }

    [Fact]
    public void The_settings_store_round_trips_and_falls_back_to_defaults_on_corruption()
    {
        using var temp = new TempDirectory("settings");
        var path = Path.Combine(temp.Path, "settings.json");
        var store = new JsonDiagnosticSettingsStore(
            path,
            new LinuxAtomicFileWriterFactory(),
            new LinuxFileSystemAdapter());
        var targets = new DiagnosticTargets("localhost", "https://localhost/");

        var saved = store.Save(targets);
        var loaded = store.Load();

        Assert.True(saved.IsSuccess);
        Assert.Equal(targets, loaded);
        File.WriteAllText(path, "{broken");
        Assert.Equal(DiagnosticTargets.Default, store.Load());
    }

    [Fact]
    public async Task The_file_report_store_writes_owner_only_local_and_masked_export_files()
    {
        using var temp = new TempDirectory("reports");
        var store = new FileDiagnosticReportStore(
            Path.Combine(temp.Path, "state"),
            new LinuxAtomicFileWriterFactory(),
            new FakeIntegrationClock());
        var fixture = FixtureLoader.Load("sensitive-data");
        var parts = CreateRun(fixture, out var run);
        Assert.True(parts);
        var report = await new DiagnosticReportBuilder(new FixedEnvironment(), "0.1.0").BuildAsync(run!);

        var local = await store.SaveLocalAsync(report);
        var exportPath = Path.Combine(temp.Path, "exported.json");
        var export = await store.SaveExportAsync(exportPath, new ReportMasker().Mask(report));

        Assert.True(local.IsSuccess);
        Assert.True(export.IsSuccess);
        Assert.True(File.Exists(local.Value));
        Assert.True(File.Exists(exportPath));
        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite,
            File.GetUnixFileMode(local.Value));
        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite,
            File.GetUnixFileMode(exportPath));
        var exportJson = File.ReadAllText(exportPath);
        Assert.True(DiagnosticReportSerializer.DeserializeExport(exportJson).IsSuccess);
        foreach (var secret in fixture.SensitiveValues!)
        {
            Assert.DoesNotContain(secret, exportJson, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_file_report_store_reports_an_unwritable_export_destination()
    {
        using var temp = new TempDirectory("reports-failure");
        var store = new FileDiagnosticReportStore(
            Path.Combine(temp.Path, "state"),
            new LinuxAtomicFileWriterFactory(),
            new FakeIntegrationClock());
        var fixture = FixtureLoader.Load("sensitive-data");
        Assert.True(CreateRun(fixture, out var run));
        var report = await new DiagnosticReportBuilder(new FixedEnvironment(), "0.1.0").BuildAsync(run!);
        var export = await store.SaveExportAsync(temp.Path, new ReportMasker().Mask(report));

        Assert.True(export.IsFailure);
        Assert.Equal(DiagnosticErrorCodes.ExportFailed, export.Error.Code);
    }

    [Fact]
    public async Task The_file_report_store_keeps_per_run_files_and_a_bounded_history_index()
    {
        using var temp = new TempDirectory("history");
        var clock = new FakeIntegrationClock(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero));
        var store = new FileDiagnosticReportStore(
            Path.Combine(temp.Path, "state"),
            new LinuxAtomicFileWriterFactory(),
            clock);
        var fixture = FixtureLoader.Load("sensitive-data");
        Assert.True(CreateRun(fixture, out var firstRun));
        var first = await new DiagnosticReportBuilder(new FixedEnvironment(), "0.1.0").BuildAsync(firstRun!);
        var second = first with
        {
            RunId = DiagnosticReportBuilder.CreateRunId(new DateTimeOffset(2026, 12, 19, 11, 0, 0, TimeSpan.Zero)),
            TimestampUtc = DiagnosticReportBuilder.FormatUtc(new DateTimeOffset(2026, 12, 19, 11, 0, 0, TimeSpan.Zero)),
        };

        var firstSaved = await store.SaveLocalAsync(first);
        var secondSaved = await store.SaveLocalAsync(second);
        var listed = await store.ListHistoryAsync();

        Assert.True(firstSaved.IsSuccess);
        Assert.True(secondSaved.IsSuccess);
        Assert.True(listed.IsSuccess);
        Assert.Equal(2, listed.Value.Count);
        Assert.Equal(second.RunId, listed.Value[0].RunId);
        Assert.True((await store.LoadRunAsync(first.RunId)).IsSuccess);
        Assert.True(File.Exists(firstSaved.Value));
        Assert.True(File.Exists(secondSaved.Value));

        var stale = first with
        {
            RunId = DiagnosticReportBuilder.CreateRunId(new DateTimeOffset(2026, 10, 1, 11, 0, 0, TimeSpan.Zero)),
            TimestampUtc = DiagnosticReportBuilder.FormatUtc(new DateTimeOffset(2026, 10, 1, 11, 0, 0, TimeSpan.Zero)),
        };
        var staleSaved = await store.SaveLocalAsync(stale);
        Assert.True(staleSaved.IsFailure);

        var cleared = await store.ClearHistoryAsync();

        Assert.True(cleared.IsSuccess);
        Assert.Empty((await store.ListHistoryAsync()).Value);
        Assert.True((await store.LoadRunAsync(first.RunId)).IsFailure);
        Assert.False(File.Exists(firstSaved.Value));
        Assert.False(File.Exists(Path.Combine(temp.Path, "state", "reports", stale.RunId + ".json")));
    }

    [Fact]
    public async Task The_file_report_store_keeps_at_most_fifty_runs()
    {
        using var temp = new TempDirectory("history-cap");
        var clock = new FakeIntegrationClock(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero));
        var store = new FileDiagnosticReportStore(
            Path.Combine(temp.Path, "state"),
            new LinuxAtomicFileWriterFactory(),
            clock);
        var fixture = FixtureLoader.Load("sensitive-data");
        Assert.True(CreateRun(fixture, out var baseRun));
        var baseReport = await new DiagnosticReportBuilder(new FixedEnvironment(), "0.1.0").BuildAsync(baseRun!);
        var start = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var savedIds = new List<string>();

        for (var index = 0; index < FileDiagnosticReportStore.MaxRuns + 1; index++)
        {
            var timestamp = start.AddSeconds(index);
            var runId = DiagnosticReportBuilder.CreateRunId(timestamp);
            var report = baseReport with
            {
                RunId = runId,
                TimestampUtc = DiagnosticReportBuilder.FormatUtc(timestamp),
            };
            var saved = await store.SaveLocalAsync(report);
            Assert.True(saved.IsSuccess);
            savedIds.Add(runId);
        }

        var listed = await store.ListHistoryAsync();
        Assert.True(listed.IsSuccess);
        Assert.Equal(FileDiagnosticReportStore.MaxRuns, listed.Value.Count);
        Assert.Equal(savedIds[^1], listed.Value[0].RunId);
        Assert.DoesNotContain(listed.Value, entry => entry.RunId == savedIds[0]);
        Assert.False(File.Exists(Path.Combine(temp.Path, "state", "reports", savedIds[0] + ".json")));
        Assert.True(File.Exists(Path.Combine(temp.Path, "state", "reports", savedIds[^1] + ".json")));
    }

    private static bool CreateRun(ScenarioFixture fixture, out DiagnosticRunResult? run)
    {
        var registry = new ModuleRegistry();
        var link = new ScriptedLinkReader(fixture);
        var dns = new ScriptedDnsResolver(fixture);
        var https = new ScriptedHttpsClient(fixture);
        var module = new NetworkModule(new LinkProbe(link), new DnsProbe(dns), new HttpsProbe(https));
        Assert.True(registry.Register(module).IsSuccess);
        var engine = new DiagnosticEngine(registry, new FakeIntegrationClock());
        var result = engine.RunAsync(new DiagnosticRunRequest(
            NetworkModule.ModuleId,
            new DiagnosticTargets(fixture.Targets.DnsHost, fixture.Targets.HttpsUrl))).GetAwaiter().GetResult();
        run = result.IsSuccess ? result.Value : null;
        return result.IsSuccess;
    }
}
