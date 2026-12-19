// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Platform.Linux;
using Diagnostics.App;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Presentation;
using Diagnostics.Core.Reports;
using Diagnostics.IntegrationTests.Support;

namespace Diagnostics.IntegrationTests;

public sealed class PresenterStorageIntegrationTests
{
    [Fact]
    public async Task The_presenter_engine_probe_report_storage_path_writes_local_and_masked_export_files()
    {
        using var temp = new TempDirectory("presenter-storage");
        var config = Path.Combine(temp.Path, "config");
        var state = Path.Combine(temp.Path, "state");
        Directory.CreateDirectory(config);
        Directory.CreateDirectory(state);
        var fixture = FixtureLoader.Load("sensitive-data");
        var processes = new ScriptedProcessRunner()
            .EnqueueSuccess("wlan0:wifi:connected:Home\n")
            .EnqueueSuccess("GENERAL.HWADDR:AA:BB:CC:DD:EE:FF\nIP4.DNS[1]:192.168.1.10\nIP6.DNS[1]:1.1.1.1\n")
            .EnqueueSuccess("*:SecretWifi\n");
        using var root = new CompositionRoot(
            config,
            state,
            processes,
            new ScriptedDnsResolver(fixture),
            new ScriptedHttpsClient(fixture),
            new FakeIntegrationClock(),
            new FixedEnvironment(),
            new LinuxAtomicFileWriterFactory(),
            new LinuxFileSystemAdapter(),
            "0.1.0");
        var summaryView = new StubSummaryView();
        await using var summary = new SummaryPresenter(
            summaryView,
            root.Registry,
            root.Engine,
            root.Session,
            root.SettingsStore,
            root.ReportBuilder,
            root.ReportStore,
            root.Clock);
        await summary.InitializeAsync();
        await summary.ActivateAsync();

        await summary.RunAsync(new DiagnosticTargets("localhost", "https://localhost/"));

        Assert.Equal(DiagnosticSummaryCalculator.OutcomeSuccess, summaryView.Snapshot!.Summary.Outcome);
        Assert.Equal(3, summaryView.Snapshot.Summary.Counts.Success);
        var reportFiles = Directory.GetFiles(Path.Combine(state, "reports"), "*.json");
        var localPath = Assert.Single(reportFiles);
        var localReport = DiagnosticReportSerializer.Deserialize(File.ReadAllText(localPath));
        Assert.True(localReport.IsSuccess);
        Assert.Equal(3, localReport.Value.Probes.Count);
        Assert.Contains("SecretWifi", File.ReadAllText(localPath), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(config, "settings.json")));
        Assert.True(File.Exists(Path.Combine(state, "history.json")));
        var history = DiagnosticReportSerializer.DeserializeHistory(File.ReadAllText(Path.Combine(state, "history.json")));
        Assert.True(history.IsSuccess);
        Assert.Single(history.Value.Runs);

        var reportView = new StubReportView();
        var exportPath = Path.Combine(temp.Path, "exported-masked.json");
        var picker = new StubFilePicker { SavePath = exportPath };
        await using var report = new ReportPresenter(
            reportView,
            root.Session,
            root.Masker,
            picker,
            root.ReportStore,
            root.Clock);
        await report.InitializeAsync();
        Assert.True(reportView.Snapshot!.HasReport);
        Assert.Contains("SecretWifi", reportView.Snapshot.LocalJson, StringComparison.Ordinal);

        await report.ExportAsync();

        Assert.True(File.Exists(exportPath));
        var exportJson = File.ReadAllText(exportPath);
        var exported = DiagnosticReportSerializer.DeserializeExport(exportJson);
        Assert.True(exported.IsSuccess);
        Assert.Equal(["dns_servers", "mac_address", "public_ip", "ssid"], exported.Value.Redaction.RedactedTypes.OrderBy(value => value, StringComparer.Ordinal).ToArray());
        foreach (var secret in fixture.SensitiveValues!)
        {
            Assert.DoesNotContain(secret, exportJson, StringComparison.Ordinal);
        }
    }
}
