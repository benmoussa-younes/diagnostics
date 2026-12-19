// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;
using Diagnostics.Core.Tests.Fakes;

namespace Diagnostics.Core.Tests;

public sealed class EngineTests
{
    [Fact]
    public async Task A_dependent_probe_runs_after_its_dependency_succeeds()
    {
        var first = new MockProbe(TestProbes.Descriptor("first"));
        var second = new MockProbe(TestProbes.Descriptor("second", ["first"]));
        var registry = Registry(new TestModule("m", "0.1.0", [second, first]));
        var engine = new DiagnosticEngine(registry, new FakeClock());

        var result = await engine.RunAsync(new DiagnosticRunRequest("m", DiagnosticTargets.Default));

        Assert.True(result.IsSuccess);
        Assert.Equal(["first", "second"], result.Value.Probes.Select(item => item.Result.ProbeId).ToArray());
        Assert.Equal(1, second.CallCount);
    }

    [Fact]
    public async Task A_probe_whose_dependency_failed_is_not_executed()
    {
        var failure = new ProbeOutcome(
            DiagnosticStatus.Failure,
            "first-target",
            new ProbeMeasurement("failure", []),
            [],
            "explicit failure",
            [],
            "test.failure");
        var first = new MockProbe(TestProbes.Descriptor("first"), (_, _) => Task.FromResult(failure));
        var second = new MockProbe(TestProbes.Descriptor("second", ["first"]));
        var third = new MockProbe(TestProbes.Descriptor("third"));
        var registry = Registry(new TestModule("m", "0.1.0", [first, second, third]));
        var engine = new DiagnosticEngine(registry, new FakeClock());

        var result = await engine.RunAsync(new DiagnosticRunRequest("m", DiagnosticTargets.Default));

        Assert.True(result.IsSuccess);
        Assert.Equal(0, second.CallCount);
        var dependent = result.Value.Probes.Single(item => item.Result.ProbeId == "second").Result;
        Assert.Equal(DiagnosticStatus.NotTested, dependent.Status);
        Assert.Equal(DiagnosticErrorCodes.DependencyUnsatisfied, dependent.ErrorCode);
        Assert.Contains("first", dependent.Interpretation, StringComparison.Ordinal);
        Assert.Equal(1, third.CallCount);
    }

    [Fact]
    public async Task Cancellation_before_the_run_marks_every_probe_not_tested_without_executing_any()
    {
        var first = new MockProbe(TestProbes.Descriptor("first"));
        var second = new MockProbe(TestProbes.Descriptor("second", ["first"]));
        var registry = Registry(new TestModule("m", "0.1.0", [first, second]));
        var engine = new DiagnosticEngine(registry, new FakeClock());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var result = await engine.RunAsync(new DiagnosticRunRequest("m", DiagnosticTargets.Default), cancellationToken: cancellation.Token);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.Cancelled);
        Assert.Equal(0, first.CallCount);
        Assert.Equal(0, second.CallCount);
        Assert.All(result.Value.Probes, probe => Assert.Equal(DiagnosticStatus.NotTested, probe.Result.Status));
    }

    [Fact]
    public async Task Cancellation_during_a_probe_interrupts_it_and_skips_the_remaining_probes()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = new MockProbe(TestProbes.Descriptor("slow"), async (_, token) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return MockProbe.Success("slow");
        });
        var after = new MockProbe(TestProbes.Descriptor("after"));
        var registry = Registry(new TestModule("m", "0.1.0", [slow, after]));
        var engine = new DiagnosticEngine(registry, new FakeClock());
        using var cancellation = new CancellationTokenSource();

        var running = engine.RunAsync(new DiagnosticRunRequest("m", DiagnosticTargets.Default), cancellationToken: cancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        cancellation.Cancel();
        var result = await running.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.Cancelled);
        Assert.True(slow.LastToken.IsCancellationRequested);
        Assert.Equal(0, after.CallCount);
        var slowResult = result.Value.Probes.Single(item => item.Result.ProbeId == "slow").Result;
        Assert.Equal(DiagnosticStatus.Indeterminate, slowResult.Status);
        Assert.Equal(DiagnosticErrorCodes.ProbeCancelled, slowResult.ErrorCode);
        var afterResult = result.Value.Probes.Single(item => item.Result.ProbeId == "after").Result;
        Assert.Equal(DiagnosticStatus.NotTested, afterResult.Status);
        Assert.Equal(DiagnosticSummaryCalculator.OutcomeIncomplete, result.Value.Summary.Outcome);
    }

    [Fact]
    public async Task A_probe_exceeding_its_timeout_is_indeterminate_and_dependents_are_not_tested()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = new MockProbe(
            TestProbes.Descriptor("slow", timeout: TimeSpan.FromSeconds(5)),
            async (_, token) =>
            {
                started.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return MockProbe.Success("slow");
            });
        var dependent = new MockProbe(TestProbes.Descriptor("dependent", ["slow"]));
        var registry = Registry(new TestModule("m", "0.1.0", [slow, dependent]));
        var clock = new FakeClock();
        var engine = new DiagnosticEngine(registry, clock);

        var running = engine.RunAsync(new DiagnosticRunRequest("m", DiagnosticTargets.Default));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(1, clock.PendingCount);
        clock.Advance(TimeSpan.FromSeconds(5));
        var result = await running.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.True(result.IsSuccess);
        var slowResult = result.Value.Probes.Single(item => item.Result.ProbeId == "slow").Result;
        Assert.Equal(DiagnosticStatus.Indeterminate, slowResult.Status);
        Assert.Equal(DiagnosticErrorCodes.ProbeTimeout, slowResult.ErrorCode);
        Assert.Equal(5000, slowResult.DurationMilliseconds);
        Assert.Equal(0, dependent.CallCount);
        Assert.Equal(DiagnosticStatus.NotTested, result.Value.Probes.Single(item => item.Result.ProbeId == "dependent").Result.Status);
    }

    [Fact]
    public async Task An_independent_probe_still_runs_after_another_probe_fails()
    {
        var failure = new ProbeOutcome(
            DiagnosticStatus.Failure,
            "dns-target",
            new ProbeMeasurement("failure", []),
            [],
            "failure",
            []);
        var dns = new MockProbe(TestProbes.Descriptor("dns"), (_, _) => Task.FromResult(failure));
        var https = new MockProbe(TestProbes.Descriptor("https"));
        var registry = Registry(new TestModule("m", "0.1.0", [dns, https]));
        var engine = new DiagnosticEngine(registry, new FakeClock());

        var result = await engine.RunAsync(new DiagnosticRunRequest("m", DiagnosticTargets.Default));

        Assert.True(result.IsSuccess);
        Assert.Equal(1, https.CallCount);
        Assert.Equal(2, result.Value.Summary.Counts.Success + result.Value.Summary.Counts.Failure);
    }

    [Fact]
    public async Task An_unknown_module_returns_a_failure_result()
    {
        var engine = new DiagnosticEngine(new ModuleRegistry(), new FakeClock());

        var result = await engine.RunAsync(new DiagnosticRunRequest("missing", DiagnosticTargets.Default));

        Assert.True(result.IsFailure);
        Assert.Equal(DiagnosticErrorCodes.ModuleUnknown, result.Error.Code);
    }

    [Fact]
    public async Task A_probe_exception_becomes_a_failure_result()
    {
        var throwing = new MockProbe(
            TestProbes.Descriptor("boom"),
            (_, _) => throw new InvalidOperationException("boom"));
        var registry = Registry(new TestModule("m", "0.1.0", [throwing]));
        var engine = new DiagnosticEngine(registry, new FakeClock());

        var result = await engine.RunAsync(new DiagnosticRunRequest("m", DiagnosticTargets.Default));

        Assert.True(result.IsSuccess);
        var probe = result.Value.Probes[0].Result;
        Assert.Equal(DiagnosticStatus.Failure, probe.Status);
        Assert.Equal(DiagnosticErrorCodes.ProbeException, probe.ErrorCode);
        Assert.Contains("InvalidOperationException", probe.Evidence[0].Value, StringComparison.Ordinal);
    }

    private static ModuleRegistry Registry(IDiagnosticModule module)
    {
        var registry = new ModuleRegistry();
        var registered = registry.Register(module);
        Assert.True(registered.IsSuccess, registered.IsSuccess ? string.Empty : registered.Error.Message);
        return registry;
    }
}
