// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Presentation;
using Diagnostics.Core.Reports;
using Diagnostics.Core.Tests.Fakes;

namespace Diagnostics.Core.Tests;

public sealed class HistoryAndProgressTests
{
    [Fact]
    public async Task The_history_presenter_groups_runs_by_day_and_selects_a_past_run_for_reading()
    {
        var store = new MockReportStore();
        var todayReport = await BuildReportAsync(new DateTimeOffset(2026, 12, 19, 10, 22, 0, TimeSpan.Zero));
        var yesterdayReport = await BuildReportAsync(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));
        var earlierReport = await BuildReportAsync(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero));
        store.Runs[todayReport.RunId] = todayReport;
        store.Runs[yesterdayReport.RunId] = yesterdayReport;
        store.Runs[earlierReport.RunId] = earlierReport;
        store.HistoryEntries.AddRange(
        [
            Entry(todayReport),
            Entry(yesterdayReport),
            Entry(earlierReport),
        ]);
        var session = new DiagnosticSession();
        var view = new FakeHistoryView();
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero));
        await using var presenter = new HistoryPresenter(view, store, session, clock);

        await presenter.InitializeAsync();

        Assert.True(view.Snapshot!.HasRuns);
        Assert.Equal(["Today", "Yesterday", "Earlier"], view.Snapshot.Groups.Select(group => group.Label).ToArray());
        Assert.Equal(3, view.Snapshot.Groups.Sum(group => group.Runs.Count));

        await presenter.SelectRunAsync(yesterdayReport.RunId);

        Assert.Equal(yesterdayReport.RunId, session.CurrentReport!.RunId);
        Assert.Null(session.CurrentRun);
        Assert.Null(session.SelectedProbeId);
        Assert.Equal(yesterdayReport.RunId, view.Snapshot.SelectedRunId);
    }

    [Fact]
    public async Task The_history_presenter_clears_history_and_current_run()
    {
        var store = new MockReportStore();
        var report = await BuildReportAsync(new DateTimeOffset(2026, 12, 19, 10, 22, 0, TimeSpan.Zero));
        store.Runs[report.RunId] = report;
        store.HistoryEntries.Add(Entry(report));
        var session = new DiagnosticSession();
        session.SetReport(report);
        var view = new FakeHistoryView();
        await using var presenter = new HistoryPresenter(view, store, session, new FakeClock());
        await presenter.InitializeAsync();

        await presenter.ClearAsync();

        Assert.Equal(1, store.ClearHistoryCount);
        Assert.Empty(session.History);
        Assert.Null(session.CurrentReport);
        Assert.False(view.Snapshot!.HasRuns);
        Assert.Equal("History cleared.", view.Snapshot.StatusMessage);
    }

    [Fact]
    public async Task The_engine_reports_probe_start_and_completion_progress()
    {
        var first = new MockProbe(TestProbes.Descriptor("first"));
        var second = new MockProbe(TestProbes.Descriptor("second", ["first"]));
        var registry = new ModuleRegistry();
        Assert.True(registry.Register(new TestModule("m", "0.1.0", [first, second])).IsSuccess);
        var engine = new DiagnosticEngine(registry, new FakeClock());
        var progress = new CollectingProgress();

        var result = await engine.RunAsync(new DiagnosticRunRequest("m", DiagnosticTargets.Default), progress);

        Assert.True(result.IsSuccess);
        Assert.Equal(
            [
                ("first", true),
                ("first", false),
                ("second", true),
                ("second", false),
            ],
            progress.Events.Select(item => (item.ProbeId, item.IsRunning)).ToArray());
    }

    private static async Task<DiagnosticReport> BuildReportAsync(DateTimeOffset completedAt)
    {
        var registry = new ModuleRegistry();
        var link = TestProbes.ConnectedLink("ExampleWifi", "AA:BB:CC:DD:EE:FF", ["192.168.1.10"]);
        var dns = new MockDnsResolver();
        var https = new MockHttpsClient();
        var module = TestProbes.NetworkModule(link, dns, https);
        Assert.True(registry.Register(module).IsSuccess);
        var engine = new DiagnosticEngine(registry, new FakeClock(completedAt));
        var run = await engine.RunAsync(new DiagnosticRunRequest("network", DiagnosticTargets.Default));
        Assert.True(run.IsSuccess);
        var builder = new DiagnosticReportBuilder(new MockEnvironment(), "0.1.0");
        return await builder.BuildAsync(run.Value);
    }

    private static ReportHistoryEntry Entry(DiagnosticReport report) =>
        new(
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
            report.Probes.Sum(probe => probe.DurationMilliseconds));

    private sealed class CollectingProgress : IProgress<ProbeRunProgress>
    {
        public List<ProbeRunProgress> Events { get; } = [];

        public void Report(ProbeRunProgress value) => Events.Add(value);
    }
}
