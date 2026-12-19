// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Security.Cryptography;
using Core.Execution;
using Core.Platform.Linux;
using Diagnostics.App;
using Diagnostics.App.Adapters;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Reports;
using Diagnostics.IntegrationTests.Support;

namespace Diagnostics.IntegrationTests;

public sealed class ReadOnlyAndBoundaryTests
{
    [Fact]
    public async Task A_diagnostic_run_leaves_networkmanager_connections_and_the_resolver_configuration_unchanged()
    {
        var runner = new SystemProcessRunner();
        var beforeConnections = await ReadConnectionsAsync(runner);
        var beforeResolver = ReadResolver();
        using var temp = new TempDirectory("readonly");
        var config = Path.Combine(temp.Path, "config");
        var state = Path.Combine(temp.Path, "state");
        Directory.CreateDirectory(config);
        Directory.CreateDirectory(state);
        using var root = new CompositionRoot(
            config,
            state,
            runner,
            new SystemDnsResolver(),
            new HttpClientHttpsClient(),
            new SystemDiagnosticsClock(),
            new FixedEnvironment(),
            new LinuxAtomicFileWriterFactory(),
            new LinuxFileSystemAdapter(),
            "0.1.0");

        var run = await root.Engine.RunAsync(new DiagnosticRunRequest(
            "network",
            new DiagnosticTargets("localhost", "https://127.0.0.1:1/")));
        Assert.True(run.IsSuccess);

        var afterConnections = await ReadConnectionsAsync(runner);
        var afterResolver = ReadResolver();

        Assert.Equal(beforeConnections, afterConnections);
        Assert.Equal(beforeResolver, afterResolver);
    }

    [Fact]
    public void The_source_never_starts_a_shell_or_requests_privilege()
    {
        var root = RepositoryRoot();
        var forbidden = new[]
        {
            "UseShellExecute = true",
            "pkexec",
            "polkit",
            "/bin/sh",
            "/bin/bash",
            "Process.Start",
        };
        var offenders = Directory
            .EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(path => forbidden
                .Where(token => File.ReadAllText(path).Contains(token, StringComparison.Ordinal))
                .Select(token => $"{path}:{token}"))
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Presentations_and_views_never_call_engines_probes_or_storage_directly()
    {
        var root = RepositoryRoot();
        var forbidden = new[]
        {
            "IDiagnosticEngine",
            "IDiagnosticReportBuilder",
            "IReportStore",
            "IHttpsClient",
            "INetworkManagerLinkReader",
            "IDnsResolver",
            "HttpClient",
            "ProcessRequest",
            "Process.Start",
        };
        var files = Directory
            .EnumerateFiles(Path.Combine(root, "src", "Diagnostics.App", "Views"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToArray();
        var offenders = files
            .SelectMany(path => forbidden
                .Where(token => File.ReadAllText(path).Contains(token, StringComparison.Ordinal))
                .Select(token => $"{path}:{token}"))
            .ToArray();

        Assert.NotEmpty(files);
        Assert.Empty(offenders);
    }

    [Fact]
    public void The_application_xaml_uses_only_core_ui_theme_includes_without_a_custom_theme()
    {
        var root = RepositoryRoot();
        var xamlFiles = Directory
            .EnumerateFiles(Path.Combine(root, "src", "Diagnostics.App"), "*.axaml", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToArray();
        var appXaml = File.ReadAllText(Path.Combine(root, "src", "Diagnostics.App", "App.axaml"));

        Assert.Equal(["App.axaml"], xamlFiles.Select(Path.GetFileName).ToArray());
        Assert.DoesNotContain("<Application.Resources", appXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<Application.Styles", appXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ResourceInclude", appXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("StyleInclude", appXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<Style ", appXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("SolidColorBrush", appXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Diagnostics.App", appXaml.Replace("x:Class=\"Diagnostics.App.App\"", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public void The_project_pins_core_v0_5_0_without_modifying_it()
    {
        var root = RepositoryRoot();
        var version = File.ReadAllText(Path.Combine(root, "CORE_VERSION")).Trim();
        var commit = File.ReadAllText(Path.Combine(root, "CORE_COMMIT")).Trim();

        Assert.Equal("v0.5.0", version);
        Assert.Equal("1bbdf4ebc280e4b31893623800cc3488d56e51b4", commit);
        var coreVersion = typeof(global::Core.Results.CoreError).Assembly.GetName().Version;
        Assert.NotNull(coreVersion);
        Assert.Equal(0, coreVersion.Major);
        Assert.Equal(5, coreVersion.Minor);
    }

    [Fact]
    public void The_example_reports_match_the_versioned_schema()
    {
        var root = RepositoryRoot();
        var localJson = File.ReadAllText(Path.Combine(root, "examples", "report.example.json"));
        var exportJson = File.ReadAllText(Path.Combine(root, "examples", "report-export.example.json"));

        var local = DiagnosticReportSerializer.Deserialize(localJson);
        var export = DiagnosticReportSerializer.DeserializeExport(exportJson);

        Assert.True(local.IsSuccess, local.IsSuccess ? string.Empty : local.Error.Message);
        Assert.True(export.IsSuccess, export.IsSuccess ? string.Empty : export.Error.Message);
        Assert.Equal("0.1.0", local.Value.SchemaVersion);
        Assert.Equal(local.Value.RunId, export.Value.RunId);
        foreach (var secret in new[] { "ExampleWifi", "AA:BB:CC:DD:EE:FF", "203.0.113.42", "192.0.2.53", "198.51.100.53" })
        {
            Assert.Contains(secret, localJson, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, exportJson, StringComparison.Ordinal);
        }

        Assert.Equal(
            ["dns_servers", "mac_address", "public_ip", "ssid"],
            export.Value.Redaction.RedactedTypes.OrderBy(value => value, StringComparer.Ordinal).ToArray());
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Diagnostics.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("The repository root could not be found.");
    }

    private static async Task<string> ReadConnectionsAsync(IProcessRunner runner)
    {
        var result = await runner.RunAsync(new ProcessRequest(
            "nmcli",
            ["-t", "-f", "NAME,UUID,TYPE", "connection", "show"],
            Timeout: TimeSpan.FromSeconds(5),
            MaxOutputBytes: 65_536));

        return result.IsSuccess && result.Value.ExitCode == 0
            ? result.Value.StandardOutput
            : "unavailable";
    }

    private static string ReadResolver()
    {
        try
        {
            return File.Exists("/etc/resolv.conf")
                ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes("/etc/resolv.conf")))
                : "absent";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return "unreadable";
        }
    }
}
