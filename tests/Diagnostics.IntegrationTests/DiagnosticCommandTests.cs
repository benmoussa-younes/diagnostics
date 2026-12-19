// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Platform.Linux;
using Diagnostics.App;
using Diagnostics.Core.Reports;
using Diagnostics.IntegrationTests.Support;

namespace Diagnostics.IntegrationTests;

public sealed class DiagnosticCommandTests
{
    [Fact]
    public async Task The_json_command_prints_only_a_parseable_report()
    {
        using var temp = new TempDirectory("command-json");
        using var root = CreateRoot(temp);
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await DiagnosticCommand.RunAsync(
            root,
            ["--diagnose", "--json"],
            output,
            error);

        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, error.ToString());
        var report = DiagnosticReportSerializer.Deserialize(output.ToString());
        Assert.True(report.IsSuccess, report.IsSuccess ? string.Empty : report.Error.Message);
        Assert.Equal("0.1.0", report.Value.SchemaVersion);
        Assert.Equal(3, report.Value.Probes.Count);
        Assert.DoesNotContain("local_report=", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_command_writes_a_masked_export_and_keeps_json_stdout_clean()
    {
        using var temp = new TempDirectory("command-export");
        using var root = CreateRoot(temp);
        var exportPath = Path.Combine(temp.Path, "masked.json");
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await DiagnosticCommand.RunAsync(
            root,
            ["--diagnose", "--json", "--dns", "localhost", "--https", "https://localhost/", "--export", exportPath],
            output,
            error);

        Assert.Equal(0, exitCode);
        Assert.True(DiagnosticReportSerializer.Deserialize(output.ToString()).IsSuccess);
        Assert.True(File.Exists(exportPath));
        Assert.Contains($"export={exportPath}", error.ToString(), StringComparison.Ordinal);
        var exportJson = File.ReadAllText(exportPath);
        Assert.True(DiagnosticReportSerializer.DeserializeExport(exportJson).IsSuccess);
        Assert.DoesNotContain("SecretWifi", exportJson, StringComparison.Ordinal);
        Assert.DoesNotContain("AA:BB:CC:DD:EE:FF", exportJson, StringComparison.Ordinal);
        Assert.DoesNotContain("203.0.113.42", exportJson, StringComparison.Ordinal);
        Assert.DoesNotContain("192.168.1.10", exportJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_command_prints_the_human_summary_without_json()
    {
        using var temp = new TempDirectory("command-human");
        using var root = CreateRoot(temp);
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await DiagnosticCommand.RunAsync(
            root,
            ["--diagnose", "--dns", "localhost", "--https", "https://localhost/"],
            output,
            error);

        Assert.Equal(0, exitCode);
        Assert.Equal(string.Empty, error.ToString());
        Assert.Contains("local_report=", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("schema=0.1.0", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("probe=network.link", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_command_rejects_unknown_and_incomplete_options()
    {
        using var temp = new TempDirectory("command-options");
        using var root = CreateRoot(temp);
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.Equal(2, await DiagnosticCommand.RunAsync(root, ["--diagnose", "--unknown"], output, error));
        Assert.Contains("unknown option", error.ToString(), StringComparison.Ordinal);

        error.GetStringBuilder().Clear();
        Assert.Equal(2, await DiagnosticCommand.RunAsync(root, ["--diagnose", "--dns"], output, error));
        Assert.Contains("missing value", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_self_test_passes()
    {
        using var output = new StringWriter();

        var exitCode = SelfTest.Run(output);

        Assert.Equal(0, exitCode);
        Assert.Contains("SELF-TEST PASS", output.ToString(), StringComparison.Ordinal);
    }

    private static CompositionRoot CreateRoot(TempDirectory temp)
    {
        var config = Path.Combine(temp.Path, "config");
        var state = Path.Combine(temp.Path, "state");
        Directory.CreateDirectory(config);
        Directory.CreateDirectory(state);
        var fixture = FixtureLoader.Load("sensitive-data");
        var processes = new ScriptedProcessRunner()
            .EnqueueSuccess("wlan0:wifi:connected:Home\n")
            .EnqueueSuccess("GENERAL.HWADDR:AA:BB:CC:DD:EE:FF\nIP4.DNS[1]:192.168.1.10\nIP6.DNS[1]:1.1.1.1\n")
            .EnqueueSuccess("*:SecretWifi\n");
        return new CompositionRoot(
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
    }
}
