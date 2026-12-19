// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Modules.Network;
using Diagnostics.Core.Reports;

namespace Diagnostics.App;

internal static class SelfTest
{
    internal static int Run(TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);

        var failures = 0;
        Check(output, "version is not empty", !string.IsNullOrWhiteSpace(Program.Version), ref failures);
        Check(output, "DNS target accepts localhost", DiagnosticTargetValidator.ValidateDnsHost("localhost").IsSuccess, ref failures);
        Check(output, "DNS target rejects a hostile value", DiagnosticTargetValidator.ValidateDnsHost("bad host;rm").IsFailure, ref failures);
        Check(output, "HTTPS target rejects http", DiagnosticTargetValidator.ValidateHttpsUrl("http://localhost/").IsFailure, ref failures);
        Check(output, "HTTPS target rejects credentials", DiagnosticTargetValidator.ValidateHttpsUrl("https://user:pass@localhost/").IsFailure, ref failures);

        var registry = new ModuleRegistry();
        var module = new NetworkModule(
            new LinkProbe(new StubLinkReader()),
            new DnsProbe(new StubDnsResolver()),
            new HttpsProbe(new StubHttpsClient()));
        Check(output, "network module registers", registry.Register(module).IsSuccess, ref failures);
        Check(output, "network descriptor has three probes", module.Descriptor.Probes.Count == 3, ref failures);

        var engine = new DiagnosticEngine(registry, new SystemDiagnosticsClock());
        var run = engine
            .RunAsync(new DiagnosticRunRequest(NetworkModule.ModuleId, new DiagnosticTargets("localhost", "https://localhost/")))
            .GetAwaiter()
            .GetResult();
        Check(output, "engine run succeeds", run.IsSuccess, ref failures);

        if (run.TryGetValue(out var value))
        {
            Check(output, "summary counts three successes", value.Summary.Counts.Success == 3 && value.Summary.Counts.Total == 3, ref failures);
            Check(output, "summary outcome is success", value.Summary.Outcome == DiagnosticSummaryCalculator.OutcomeSuccess, ref failures);

            var builder = new DiagnosticReportBuilder(new StubEnvironment(), Program.Version);
            var report = builder.BuildAsync(value).GetAwaiter().GetResult();
            var serialized = DiagnosticReportSerializer.Serialize(report);
            var parsed = DiagnosticReportSerializer.Deserialize(serialized);
            Check(output, "report round-trips", parsed.IsSuccess && parsed.Value.Probes.Count == 3, ref failures);
            Check(output, "local report carries sensitive values", serialized.Contains("SecretWifi", StringComparison.Ordinal) && serialized.Contains("203.0.113.42", StringComparison.Ordinal), ref failures);

            var masked = new ReportMasker().Mask(report);
            var maskedJson = DiagnosticReportSerializer.Serialize(masked);
            Check(output, "masked report removes sensitive values", !maskedJson.Contains("SecretWifi", StringComparison.Ordinal) && !maskedJson.Contains("AA:BB:CC:DD:EE:FF", StringComparison.Ordinal) && !maskedJson.Contains("203.0.113.42", StringComparison.Ordinal) && !maskedJson.Contains("192.168.1.10", StringComparison.Ordinal), ref failures);
            Check(output, "masked report round-trips", DiagnosticReportSerializer.DeserializeExport(maskedJson).IsSuccess, ref failures);
        }

        if (failures == 0)
        {
            output.WriteLine("SELF-TEST PASS");
            return 0;
        }

        return 1;
    }

    private static void Check(TextWriter output, string name, bool passed, ref int failures)
    {
        if (!passed)
        {
            output.WriteLine($"SELF-TEST FAIL: {name}");
            failures++;
        }
    }

    private sealed class StubLinkReader : INetworkManagerLinkReader
    {
        public Task<Result<LinkObservation>> ReadAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Result<LinkObservation>.Success(new LinkObservation(
                LinkState.Connected,
                "wlan0",
                "wifi",
                "Home",
                "SecretWifi",
                "AA:BB:CC:DD:EE:FF",
                ["192.168.1.10"])));
    }

    private sealed class StubDnsResolver : IDnsResolver
    {
        public Task<Result<DnsResolution>> ResolveAsync(string host, CancellationToken cancellationToken) =>
            Task.FromResult(Result<DnsResolution>.Success(new DnsResolution(["203.0.113.42"])));
    }

    private sealed class StubHttpsClient : IHttpsClient
    {
        public Task<Result<HttpsResponse>> GetAsync(Uri url, CancellationToken cancellationToken) =>
            Task.FromResult(Result<HttpsResponse>.Success(new HttpsResponse(200, "text/plain", 12, false)));
    }

    private sealed class StubEnvironment : IEnvironmentInfoProvider
    {
        public Task<EnvironmentInfo> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new EnvironmentInfo("Debian 13", "6.12", "1.52.0"));
    }
}
