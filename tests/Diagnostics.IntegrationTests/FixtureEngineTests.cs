// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Modules.Network;
using Diagnostics.Core.Reports;
using Diagnostics.IntegrationTests.Support;

namespace Diagnostics.IntegrationTests;

public sealed class FixtureEngineTests
{
    [Fact]
    public async Task The_connected_fixture_runs_the_three_probes_to_success()
    {
        var fixture = FixtureLoader.Load("connected");
        var parts = Create(fixture);
        var engine = new DiagnosticEngine(parts.Registry, new FakeIntegrationClock());

        var result = await engine.RunAsync(Request(fixture));

        Assert.True(result.IsSuccess);
        AssertFixtureExpected(result.Value, fixture);
        Assert.Equal(1, parts.Dns.CallCount);
        Assert.Equal(1, parts.Https.CallCount);
        Assert.All(result.Value.Probes, probe => Assert.Equal(ProbeResult.CurrentResultVersion, probe.Result.ResultVersion));
    }

    [Fact]
    public async Task The_link_missing_fixture_fails_link_and_marks_dependents_not_tested_without_running_them()
    {
        var fixture = FixtureLoader.Load("link-missing");
        var parts = Create(fixture);
        var engine = new DiagnosticEngine(parts.Registry, new FakeIntegrationClock());

        var result = await engine.RunAsync(Request(fixture));

        Assert.True(result.IsSuccess);
        AssertFixtureExpected(result.Value, fixture);
        Assert.Equal(0, parts.Dns.CallCount);
        Assert.Equal(0, parts.Https.CallCount);
        Assert.All(
            result.Value.Probes.Where(probe => probe.Result.ProbeId != LinkProbe.ProbeId),
            probe => Assert.Equal(DiagnosticErrorCodes.DependencyUnsatisfied, probe.Result.ErrorCode));
    }

    [Fact]
    public async Task The_dns_failure_fixture_still_runs_https_without_claiming_internet_connectivity()
    {
        var fixture = FixtureLoader.Load("dns-failure");
        var parts = Create(fixture);
        var engine = new DiagnosticEngine(parts.Registry, new FakeIntegrationClock());

        var result = await engine.RunAsync(Request(fixture));

        Assert.True(result.IsSuccess);
        AssertFixtureExpected(result.Value, fixture);
        Assert.Equal(1, parts.Https.CallCount);
        Assert.Equal(DiagnosticStatus.Success, result.Value.Probes.Single(probe => probe.Result.ProbeId == HttpsProbe.ProbeId).Result.Status);
        Assert.DoesNotContain("tout va bien", result.Value.Summary.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Internet", result.Value.Summary.Headline, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Internet", result.Value.Summary.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_timeout_fixture_produces_an_indeterminate_duration_and_keeps_running_https()
    {
        var fixture = FixtureLoader.Load("timeout");
        var parts = Create(fixture);
        var clock = new FakeIntegrationClock();
        var engine = new DiagnosticEngine(parts.Registry, clock);

        var running = engine.RunAsync(Request(fixture));
        await parts.Dns.Started.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(1, clock.PendingCount);
        clock.Advance(TimeSpan.FromSeconds(5));
        var result = await running.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.True(result.IsSuccess);
        AssertFixtureExpected(result.Value, fixture);
        var dns = result.Value.Probes.Single(probe => probe.Result.ProbeId == DnsProbe.ProbeId).Result;
        Assert.Equal(DiagnosticErrorCodes.ProbeTimeout, dns.ErrorCode);
        Assert.Equal(5_000, dns.DurationMilliseconds);
        Assert.Equal(1, parts.Https.CallCount);
    }

    [Fact]
    public async Task The_cancellation_fixture_stops_the_running_probe_and_skips_the_remaining_probe()
    {
        var fixture = FixtureLoader.Load("cancellation");
        var parts = Create(fixture);
        var clock = new FakeIntegrationClock();
        var engine = new DiagnosticEngine(parts.Registry, clock);
        using var cancellation = new CancellationTokenSource();

        var running = engine.RunAsync(Request(fixture), cancellationToken: cancellation.Token);
        await parts.Dns.Started.WaitAsync(TimeSpan.FromSeconds(2));
        cancellation.Cancel();
        var result = await running.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.True(result.IsSuccess);
        AssertFixtureExpected(result.Value, fixture);
        Assert.True(result.Value.Cancelled);
        Assert.Equal(0, parts.Https.CallCount);
        var dns = result.Value.Probes.Single(probe => probe.Result.ProbeId == DnsProbe.ProbeId).Result;
        Assert.Equal(DiagnosticErrorCodes.ProbeCancelled, dns.ErrorCode);
        Assert.Equal(DiagnosticStatus.Indeterminate, dns.Status);
    }

    [Fact]
    public async Task The_tool_unavailable_fixture_is_indeterminate_and_skips_dependent_probes()
    {
        var fixture = FixtureLoader.Load("tool-unavailable");
        var parts = Create(fixture);
        var engine = new DiagnosticEngine(parts.Registry, new FakeIntegrationClock());

        var result = await engine.RunAsync(Request(fixture));

        Assert.True(result.IsSuccess);
        AssertFixtureExpected(result.Value, fixture);
        Assert.Equal(0, parts.Dns.CallCount);
        Assert.Equal(0, parts.Https.CallCount);
        Assert.Equal(DiagnosticErrorCodes.ToolUnavailable, result.Value.Probes[0].Result.ErrorCode);
    }

    [Fact]
    public async Task The_sensitive_data_fixture_is_complete_locally_and_fully_masked_for_export()
    {
        var fixture = FixtureLoader.Load("sensitive-data");
        var parts = Create(fixture);
        var engine = new DiagnosticEngine(parts.Registry, new FakeIntegrationClock());
        var run = await engine.RunAsync(Request(fixture));
        Assert.True(run.IsSuccess);
        var builder = new DiagnosticReportBuilder(new FixedEnvironment(), "0.1.0");
        var report = await builder.BuildAsync(run.Value);
        var localJson = DiagnosticReportSerializer.Serialize(report);

        foreach (var value in fixture.SensitiveValues!)
        {
            Assert.Contains(value, localJson, StringComparison.Ordinal);
        }

        var exported = new ReportMasker().Mask(report);
        var exportJson = DiagnosticReportSerializer.Serialize(exported);

        foreach (var value in fixture.SensitiveValues!)
        {
            Assert.DoesNotContain(value, exportJson, StringComparison.Ordinal);
        }

        Assert.Equal(
            fixture.RedactedTypes!.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
            exported.Redaction.RedactedTypes.OrderBy(value => value, StringComparer.Ordinal).ToArray());
        Assert.True(DiagnosticReportSerializer.Deserialize(localJson).IsSuccess);
        Assert.True(DiagnosticReportSerializer.DeserializeExport(exportJson).IsSuccess);
    }

    private static DiagnosticRunRequest Request(ScenarioFixture fixture) =>
        new(NetworkModule.ModuleId, new DiagnosticTargets(fixture.Targets.DnsHost, fixture.Targets.HttpsUrl));

    private static Scene Create(ScenarioFixture fixture)
    {
        var registry = new ModuleRegistry();
        var link = new ScriptedLinkReader(fixture);
        var dns = new ScriptedDnsResolver(fixture);
        var https = new ScriptedHttpsClient(fixture);
        var module = new NetworkModule(new LinkProbe(link), new DnsProbe(dns), new HttpsProbe(https));
        var registered = registry.Register(module);
        Assert.True(registered.IsSuccess, registered.IsSuccess ? string.Empty : registered.Error.Message);
        return new Scene(registry, link, dns, https);
    }

    private static void AssertFixtureExpected(DiagnosticRunResult run, ScenarioFixture fixture)
    {
        foreach (var (probeId, status) in fixture.Expected.Statuses)
        {
            var result = run.Probes.Single(probe => probe.Result.ProbeId == probeId).Result;
            Assert.Equal(status, result.Status.ToMachineValue());
        }

        Assert.Equal(fixture.Expected.Counts["success"], run.Summary.Counts.Success);
        Assert.Equal(fixture.Expected.Counts["failure"], run.Summary.Counts.Failure);
        Assert.Equal(fixture.Expected.Counts["warning"], run.Summary.Counts.Warning);
        Assert.Equal(fixture.Expected.Counts["indeterminate"], run.Summary.Counts.Indeterminate);
        Assert.Equal(fixture.Expected.Counts["not_tested"], run.Summary.Counts.NotTested);
        Assert.Equal(fixture.Expected.Outcome, run.Summary.Outcome);
        Assert.Equal(fixture.Expected.Cancelled, run.Cancelled);

        if (fixture.Expected.ErrorCode is { Length: > 0 } errorCode)
        {
            Assert.Contains(run.Probes, probe => probe.Result.ErrorCode == errorCode);
        }

        if (fixture.Expected.DurationMs is { } duration)
        {
            Assert.Contains(run.Probes, probe => probe.Result.DurationMilliseconds == duration);
        }
    }

    private sealed record Scene(
        ModuleRegistry Registry,
        ScriptedLinkReader Link,
        ScriptedDnsResolver Dns,
        ScriptedHttpsClient Https);
}
