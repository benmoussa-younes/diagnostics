// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Modules.Network;
using Diagnostics.Core.Presentation;
using Diagnostics.Core.Reports;
using Diagnostics.IntegrationTests.Support;

namespace Diagnostics.IntegrationTests;

public sealed class ExtensibilityIntegrationTests
{
    [Fact]
    public async Task A_dummy_module_runs_through_the_engine_report_and_generic_presenters_unchanged()
    {
        var definition = FixtureLoader.LoadExtraModule("extra-module");
        var fixture = FixtureLoader.Load("connected");
        var registry = new ModuleRegistry();
        var network = new NetworkModule(
            new LinkProbe(new ScriptedLinkReader(fixture)),
            new DnsProbe(new ScriptedDnsResolver(fixture)),
            new HttpsProbe(new ScriptedHttpsClient(fixture)));
        Assert.True(registry.Register(network).IsSuccess);
        var order = new List<string>();
        var dummyProbes = definition.Probes
            .Select(probe => (IDiagnosticProbe)new FixtureProbe(probe, order))
            .Reverse()
            .ToArray();
        var dummy = new FixtureModule(definition, dummyProbes);
        Assert.True(registry.Register(dummy).IsSuccess);

        var clock = new FakeIntegrationClock();
        var engine = new DiagnosticEngine(registry, clock);
        var run = await engine.RunAsync(new DiagnosticRunRequest(
            definition.Module.Id,
            new DiagnosticTargets("localhost", "https://localhost/")));

        Assert.True(run.IsSuccess);
        Assert.Equal(["dummy.alpha", "dummy.beta"], order);
        Assert.Equal(definition.Expected.Outcome, run.Value.Summary.Outcome);
        Assert.Equal(definition.Expected.SummarySuccess, run.Value.Summary.Counts.Success);
        foreach (var (probeId, status) in definition.Expected.Statuses)
        {
            Assert.Equal(status, run.Value.Probes.Single(probe => probe.Result.ProbeId == probeId).Result.Status.ToMachineValue());
        }

        var report = await new DiagnosticReportBuilder(new FixedEnvironment(), "0.1.0").BuildAsync(run.Value);
        Assert.Equal("0.1.0", report.SchemaVersion);
        Assert.Equal("dummy", report.ModuleId);
        Assert.Equal("0.1.0", report.ModuleVersion);
        Assert.Equal(2, report.Probes.Count);
        var json = DiagnosticReportSerializer.Serialize(report);
        var roundTrip = DiagnosticReportSerializer.Deserialize(json);
        Assert.True(roundTrip.IsSuccess);
        Assert.Equal("dummy", roundTrip.Value.ModuleId);

        var session = new DiagnosticSession();
        var catalogView = new StubCatalogView();
        await using var catalog = new CatalogPresenter(catalogView, registry, session);
        await catalog.InitializeAsync();
        Assert.Equal(2, catalogView.Snapshot!.Modules.Count);
        catalogView.RequestModule("dummy");
        Assert.Equal("dummy", session.SelectedModuleId);

        var summaryView = new StubSummaryView();
        await using var summary = new SummaryPresenter(
            summaryView,
            registry,
            engine,
            session,
            new StubSettingsStore { Stored = new DiagnosticTargets("localhost", "https://localhost/") },
            new DiagnosticReportBuilder(new FixedEnvironment(), "0.1.0"),
            new StubReportStore(),
            clock);
        await summary.InitializeAsync();
        await summary.RunAsync(new DiagnosticTargets("localhost", "https://localhost/"));
        Assert.Equal("dummy", summaryView.Snapshot!.ModuleId);
        Assert.Equal("Dummy module", summaryView.Snapshot.ModuleDisplayName);
        Assert.All(summaryView.Snapshot.Probes, probe => Assert.Equal("Success", probe.StatusLabel));
        Assert.Equal(definition.Expected.Outcome, summaryView.Snapshot.Summary.Outcome);

        var reportView = new StubReportView();
        await using var reportPresenter = new ReportPresenter(
            reportView,
            session,
            new ReportMasker(),
            new StubFilePicker { SavePath = "/tmp/dummy-export.json" },
            new StubReportStore(),
            clock);
        await reportPresenter.InitializeAsync();
        Assert.True(reportView.Snapshot!.HasReport);
        Assert.Contains("\"moduleId\": \"dummy\"", reportView.Snapshot.LocalJson, StringComparison.Ordinal);
    }

    private sealed class FixtureModule : IDiagnosticModule
    {
        public FixtureModule(ExtraModuleFixture fixture, IReadOnlyList<IDiagnosticProbe> probes)
        {
            Probes = probes;
            Descriptor = new ModuleDescriptor(
                fixture.Module.Id,
                fixture.Module.Version,
                fixture.Module.DisplayName,
                "Test dummy module.",
                [],
                fixture.Module.Permissions,
                [.. fixture.Module.SensitiveData.Select(value => Enum.Parse<SensitiveDataType>(value, ignoreCase: true))],
                probes.Select(probe => probe.Descriptor).ToArray());
        }

        public ModuleDescriptor Descriptor { get; }

        public IReadOnlyList<IDiagnosticProbe> Probes { get; }
    }

    private sealed class FixtureProbe : IDiagnosticProbe
    {
        private readonly ExtraProbeFixture _fixture;
        private readonly List<string> _order;

        public FixtureProbe(ExtraProbeFixture fixture, List<string> order)
        {
            _fixture = fixture;
            _order = order;
            Descriptor = new ProbeDescriptor(
                fixture.Id,
                "0.1.0",
                fixture.Title,
                "Test dummy probe.",
                fixture.Dependencies,
                TimeSpan.FromSeconds(2));
        }

        public ProbeDescriptor Descriptor { get; }

        public string ResolveTarget(ProbeContext context) => _fixture.Id;

        public Task<ProbeOutcome> ExecuteAsync(ProbeContext context, CancellationToken cancellationToken)
        {
            _order.Add(_fixture.Id);
            var status = Enum.Parse<DiagnosticStatus>(_fixture.Status, ignoreCase: true);
            return Task.FromResult(new ProbeOutcome(
                status,
                _fixture.Id,
                new ProbeMeasurement("Dummy measurement.", [new MetricItem("Value", "1")]),
                [new EvidenceItem("Proof", "dummy")],
                "Dummy interpretation.",
                ["Dummy limit."]));
        }
    }
}
