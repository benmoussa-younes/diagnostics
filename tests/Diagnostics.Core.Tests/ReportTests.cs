// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Modules.Network;
using Diagnostics.Core.Reports;
using Diagnostics.Core.Tests.Fakes;

namespace Diagnostics.Core.Tests;

public sealed class ReportTests
{
    [Fact]
    public async Task The_report_carries_schema_application_module_timestamp_probes_evidence_and_environment()
    {
        var (report, _) = await BuildConnectedReportAsync();

        Assert.Equal("0.1.0", report.SchemaVersion);
        Assert.True(DiagnosticReportBuilder.IsSafeRunId(report.RunId));
        Assert.Equal("0.1.0", report.ApplicationVersion);
        Assert.Equal("network", report.ModuleId);
        Assert.Equal("0.1.0", report.ModuleVersion);
        Assert.EndsWith("Z", report.TimestampUtc, StringComparison.Ordinal);
        Assert.Equal("Debian 13", report.Environment.DebianVersion);
        Assert.Equal("6.12.0", report.Environment.KernelVersion);
        Assert.Equal("1.52.0", report.Environment.NetworkManagerVersion);
        Assert.Equal(3, report.Probes.Count);
        Assert.Equal(3, report.Summary.Success);
        Assert.Equal(3, report.Summary.Total);
        Assert.All(report.Probes, probe =>
        {
            Assert.False(string.IsNullOrWhiteSpace(probe.Target));
            Assert.True(probe.DurationMilliseconds >= 0);
            Assert.False(string.IsNullOrWhiteSpace(probe.Status));
            Assert.False(string.IsNullOrWhiteSpace(probe.StatusLabel));
            Assert.False(string.IsNullOrWhiteSpace(probe.Measurement.Summary));
            Assert.NotEmpty(probe.Limits);
        });
        Assert.Equal("success", report.Probes[0].Status);
        Assert.Equal("Success", report.Probes[0].StatusLabel);
    }

    [Fact]
    public async Task The_local_report_contains_sensitive_values_and_the_export_view_removes_them()
    {
        var (report, _) = await BuildConnectedReportAsync();
        var localJson = DiagnosticReportSerializer.Serialize(report);

        Assert.Contains("SecretWifi", localJson, StringComparison.Ordinal);
        Assert.Contains("AA:BB:CC:DD:EE:FF", localJson, StringComparison.Ordinal);
        Assert.Contains("203.0.113.42", localJson, StringComparison.Ordinal);
        Assert.Contains("192.168.1.10", localJson, StringComparison.Ordinal);

        var exported = new ReportMasker().Mask(report);
        var exportJson = DiagnosticReportSerializer.Serialize(exported);

        Assert.Equal(["dns_servers", "mac_address", "public_ip", "ssid"], exported.Redaction.RedactedTypes.OrderBy(value => value, StringComparer.Ordinal).ToArray());
        Assert.DoesNotContain("SecretWifi", exportJson, StringComparison.Ordinal);
        Assert.DoesNotContain("AA:BB:CC:DD:EE:FF", exportJson, StringComparison.Ordinal);
        Assert.DoesNotContain("203.0.113.42", exportJson, StringComparison.Ordinal);
        Assert.DoesNotContain("192.168.1.10", exportJson, StringComparison.Ordinal);
        Assert.Equal("default", exported.Redaction.Mode);
    }

    [Fact]
    public async Task Masked_export_redacts_mac_derived_interface_names()
    {
        foreach (var interfaceName in new[] { "wlx3c7895c87e37", "enx001122334455" })
        {
            var registry = new ModuleRegistry();
            var link = TestProbes.ConnectedLink(interfaceName: interfaceName);
            var dns = new MockDnsResolver
            {
                Handler = (_, _) => Task.FromResult(Result<DnsResolution>.Success(new DnsResolution(["192.0.2.10"]))),
            };
            var module = TestProbes.NetworkModule(link, dns, new MockHttpsClient());
            Assert.True(registry.Register(module).IsSuccess);
            var clock = new FakeClock(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));
            var run = await new DiagnosticEngine(registry, clock).RunAsync(new DiagnosticRunRequest(
                "network",
                new DiagnosticTargets("localhost", "https://localhost/")));
            Assert.True(run.IsSuccess);
            var report = await new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0").BuildAsync(run.Value);

            var exported = new ReportMasker().Mask(report);
            var exportJson = DiagnosticReportSerializer.Serialize(exported);

            Assert.DoesNotContain(interfaceName, exportJson, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("[redacted]", exportJson, StringComparison.Ordinal);
            Assert.Contains("mac_address", exported.Redaction.RedactedTypes);
            Assert.Equal("[redacted]", exported.Probes[0].Target);
            Assert.Contains("[redacted]", exported.Probes[0].Measurement.Summary, StringComparison.Ordinal);
            Assert.Equal(
                "[redacted]",
                exported.Probes[0].Measurement.Metrics.Single(metric => metric.Name == "Interface").Value);
        }
    }

    [Fact]
    public async Task The_local_and_exported_reports_round_trip_through_json()
    {
        var (report, _) = await BuildConnectedReportAsync();
        var localJson = DiagnosticReportSerializer.Serialize(report);
        var exportJson = DiagnosticReportSerializer.Serialize(new ReportMasker().Mask(report));

        var local = DiagnosticReportSerializer.Deserialize(localJson);
        var export = DiagnosticReportSerializer.DeserializeExport(exportJson);

        Assert.True(local.IsSuccess);
        Assert.True(export.IsSuccess);
        Assert.Equal(report.Probes.Count, local.Value.Probes.Count);
        Assert.Equal(report.Probes[0].Measurement.Metrics.Count, local.Value.Probes[0].Measurement.Metrics.Count);
        Assert.Contains("ssid", export.Value.Redaction.RedactedTypes);
    }

    [Fact]
    public async Task An_unsupported_schema_version_is_rejected_on_deserialization()
    {
        var (report, _) = await BuildConnectedReportAsync();
        var json = DiagnosticReportSerializer.Serialize(report).Replace("\"schemaVersion\": \"0.1.0\"", "\"schemaVersion\": \"9.9\"", StringComparison.Ordinal);

        var result = DiagnosticReportSerializer.Deserialize(json);

        Assert.True(result.IsFailure);
        Assert.Equal(DiagnosticErrorCodes.ReportSchemaUnsupported, result.Error.Code);
    }

    [Fact]
    public void Invalid_or_oversized_json_is_rejected()
    {
        Assert.True(DiagnosticReportSerializer.Deserialize("{not json").IsFailure);
        Assert.True(DiagnosticReportSerializer.Deserialize(new string('x', DiagnosticReportSerializer.MaxJsonCharacters + 1)).IsFailure);
        Assert.True(DiagnosticReportSerializer.DeserializeExport("{}").IsFailure);
    }

    private static async Task<(DiagnosticReport Report, DiagnosticRunResult Run)> BuildConnectedReportAsync()
    {
        var registry = new ModuleRegistry();
        var link = TestProbes.ConnectedLink(
            "SecretWifi",
            "AA:BB:CC:DD:EE:FF",
            ["192.168.1.10"]);
        var dns = new MockDnsResolver
        {
            Handler = (_, _) => Task.FromResult(Result<DnsResolution>.Success(
                new DnsResolution(["192.168.1.20", "203.0.113.42"]))),
        };
        var https = new MockHttpsClient();
        var module = TestProbes.NetworkModule(link, dns, https);
        Assert.True(registry.Register(module).IsSuccess);
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));
        var engine = new DiagnosticEngine(registry, clock);
        var run = await engine.RunAsync(new DiagnosticRunRequest("network", new DiagnosticTargets("localhost", "https://localhost/")));
        Assert.True(run.IsSuccess);

        var builder = new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0");
        var report = await builder.BuildAsync(run.Value);
        return (report, run.Value);
    }
}
