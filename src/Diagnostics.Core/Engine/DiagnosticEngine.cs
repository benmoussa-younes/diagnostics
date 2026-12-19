// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Core.Results;
using Diagnostics.Core.Contracts;

namespace Diagnostics.Core.Engine;

public sealed class DiagnosticEngine : IDiagnosticEngine
{
    private readonly IDiagnosticModuleRegistry _registry;
    private readonly IDiagnosticsClock _clock;

    public DiagnosticEngine(IDiagnosticModuleRegistry registry, IDiagnosticsClock clock)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(clock);

        _registry = registry;
        _clock = clock;
    }

    public async Task<Result<DiagnosticRunResult>> RunAsync(
        DiagnosticRunRequest request,
        IProgress<ProbeRunProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Targets);

        var found = _registry.FindModule(request.ModuleId);

        if (found.IsFailure)
        {
            return Result<DiagnosticRunResult>.Failure(found.Error);
        }

        var module = found.Value;
        var ordered = ProbeOrder.Sort(module.Descriptor.Probes);

        if (ordered.IsFailure)
        {
            return Result<DiagnosticRunResult>.Failure(ordered.Error);
        }

        var probesById = new Dictionary<string, IDiagnosticProbe>(StringComparer.Ordinal);

        foreach (var probe in module.Probes)
        {
            probesById[probe.Descriptor.Id] = probe;
        }

        var started = _clock.UtcNow;
        var results = new List<ProbeRunResult>(ordered.Value.Count);
        var statusById = new Dictionary<string, DiagnosticStatus>(StringComparer.Ordinal);
        var cancelled = false;

        foreach (var descriptor in ordered.Value)
        {
            var probe = probesById[descriptor.Id];
            var context = new ProbeContext(request.Targets, descriptor.ResultVersion);
            var target = ResolveTarget(probe, context, descriptor);

            if (cancellationToken.IsCancellationRequested)
            {
                cancelled = true;
                var cancelledResult = NotTestedResult(descriptor, target, "Not executed: diagnostic cancelled.", DiagnosticErrorCodes.NotExecuted);
                results.Add(cancelledResult);
                statusById[descriptor.Id] = DiagnosticStatus.NotTested;
                progress?.Report(new ProbeRunProgress(descriptor.Id, false, cancelledResult.Result));
                continue;
            }

            var unsatisfied = FindUnsatisfiedDependency(descriptor, statusById);

            if (unsatisfied is not null)
            {
                var dependencyStatus = statusById[unsatisfied];
                var reason = string.Concat(
                    "Not executed: dependency '",
                    unsatisfied,
                    "' is not satisfied (",
                    dependencyStatus.ToLabel(),
                    ").");
                var skippedResult = NotTestedResult(descriptor, target, reason, DiagnosticErrorCodes.DependencyUnsatisfied);
                results.Add(skippedResult);
                statusById[descriptor.Id] = DiagnosticStatus.NotTested;
                progress?.Report(new ProbeRunProgress(descriptor.Id, false, skippedResult.Result));
                continue;
            }

            progress?.Report(new ProbeRunProgress(descriptor.Id, true, null));
            var executed = await ExecuteWithTimeoutAsync(probe, descriptor, context, target, cancellationToken).ConfigureAwait(false);
            cancelled |= executed.Cancelled;
            var probeRun = new ProbeRunResult(descriptor, executed.Result);
            results.Add(probeRun);
            statusById[descriptor.Id] = executed.Result.Status;
            progress?.Report(new ProbeRunProgress(descriptor.Id, false, executed.Result));
        }

        var completed = _clock.UtcNow;
        var summary = DiagnosticSummaryCalculator.Calculate(results);

        return Result<DiagnosticRunResult>.Success(new DiagnosticRunResult(
            module.Descriptor.Id,
            module.Descriptor.Version,
            results,
            summary,
            request.Targets,
            started,
            completed,
            cancelled));
    }

    private async Task<ExecutedProbe> ExecuteWithTimeoutAsync(
        IDiagnosticProbe probe,
        ProbeDescriptor descriptor,
        ProbeContext context,
        string target,
        CancellationToken cancellationToken)
    {
        var started = _clock.UtcNow;
        using var probeCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var timeoutCancellation = new CancellationTokenSource();
        var probeTask = ExecuteSafeAsync(probe, context, target, probeCancellation.Token);
        var timeoutTask = WaitForTimeoutAsync(descriptor.Timeout, timeoutCancellation.Token);
        var cancelSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = cancellationToken.Register(
            static state => ((TaskCompletionSource<bool>)state!).TrySetResult(true),
            cancelSignal);
        var cancellationTask = cancelSignal.Task;
        var winner = await Task.WhenAny(probeTask, timeoutTask, cancellationTask).ConfigureAwait(false);

        if (ReferenceEquals(winner, probeTask))
        {
            timeoutCancellation.Cancel();
            var outcome = await probeTask.ConfigureAwait(false);
            return new ExecutedProbe(
                CreateResult(descriptor, outcome, ElapsedMilliseconds(started, _clock.UtcNow)),
                false);
        }

        if (ReferenceEquals(winner, cancellationTask))
        {
            timeoutCancellation.Cancel();
            probeCancellation.Cancel();
            _ = probeTask;
            var cancelledOutcome = new ProbeOutcome(
                DiagnosticStatus.Indeterminate,
                target,
                new ProbeMeasurement("Measurement interrupted.", []),
                [],
                "The measurement was interrupted by user cancellation.",
                ["The result does not reflect the actual state of the target."],
                DiagnosticErrorCodes.ProbeCancelled);
            return new ExecutedProbe(
                CreateResult(descriptor, cancelledOutcome, ElapsedMilliseconds(started, _clock.UtcNow)),
                true);
        }

        timeoutCancellation.Cancel();
        probeCancellation.Cancel();
        _ = probeTask;
        var seconds = descriptor.Timeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);
        var timeoutOutcome = new ProbeOutcome(
            DiagnosticStatus.Indeterminate,
            target,
            new ProbeMeasurement("Timeout exceeded.", []),
            [],
            $"The probe did not complete within the maximum delay of {seconds} s.",
            ["The maximum delay was reached; the result does not reflect the actual state of the target."],
            DiagnosticErrorCodes.ProbeTimeout);
        return new ExecutedProbe(
            CreateResult(descriptor, timeoutOutcome, ElapsedMilliseconds(started, _clock.UtcNow)),
            false);
    }

    private async Task<bool> WaitForTimeoutAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            await _clock.DelayAsync(timeout, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private static async Task<ProbeOutcome> ExecuteSafeAsync(
        IDiagnosticProbe probe,
        ProbeContext context,
        string target,
        CancellationToken cancellationToken)
    {
        try
        {
            var outcome = await probe.ExecuteAsync(context, cancellationToken).ConfigureAwait(false);

            return outcome is null
                ? new ProbeOutcome(
                    DiagnosticStatus.Indeterminate,
                    target,
                    ProbeMeasurement.Empty,
                    [],
                    "The probe produced no result.",
                    ["The result does not reflect the actual state of the target."],
                    DiagnosticErrorCodes.ProbeException)
                : outcome;
        }
        catch (OperationCanceledException)
        {
            return new ProbeOutcome(
                DiagnosticStatus.Indeterminate,
                target,
                new ProbeMeasurement("Measurement cancelled.", []),
                [],
                "The measurement was cancelled.",
                ["The result does not reflect the actual state of the target."],
                DiagnosticErrorCodes.ProbeCancelled);
        }
        catch (Exception exception)
        {
            return new ProbeOutcome(
                DiagnosticStatus.Failure,
                target,
                new ProbeMeasurement("Internal probe error.", []),
                [new EvidenceItem("Error type", exception.GetType().Name)],
                "The probe failed on an internal error.",
                ["The result does not reflect the actual state of the target."],
                DiagnosticErrorCodes.ProbeException);
        }
    }

    private static string? FindUnsatisfiedDependency(
        ProbeDescriptor descriptor,
        Dictionary<string, DiagnosticStatus> statusById)
    {
        foreach (var dependency in descriptor.Dependencies)
        {
            if (!statusById.TryGetValue(dependency, out var status) ||
                !status.SatisfiesDependency())
            {
                return dependency;
            }
        }

        return null;
    }

    private static string ResolveTarget(IDiagnosticProbe probe, ProbeContext context, ProbeDescriptor descriptor)
    {
        try
        {
            var target = probe.ResolveTarget(context);
            return string.IsNullOrWhiteSpace(target) ? descriptor.Title : target;
        }
        catch (Exception)
        {
            return descriptor.Title;
        }
    }

    private static ProbeResult CreateResult(ProbeDescriptor descriptor, ProbeOutcome outcome, long durationMilliseconds)
    {
        var target = string.IsNullOrWhiteSpace(outcome.Target) ? descriptor.Title : outcome.Target;
        var measurement = outcome.Measurement ?? ProbeMeasurement.Empty;
        var evidence = outcome.Evidence ?? [];
        var limits = outcome.Limits ?? [];

        return new ProbeResult(
            descriptor.ResultVersion,
            descriptor.Id,
            outcome.Status,
            target,
            Math.Max(0, durationMilliseconds),
            measurement,
            evidence,
            outcome.Interpretation ?? string.Empty,
            limits,
            outcome.ErrorCode);
    }

    private static ProbeRunResult NotTestedResult(
        ProbeDescriptor descriptor,
        string target,
        string interpretation,
        string errorCode) =>
        new(
            descriptor,
            new ProbeResult(
                descriptor.ResultVersion,
                descriptor.Id,
                DiagnosticStatus.NotTested,
                target,
                0,
                new ProbeMeasurement("Not executed.", []),
                [],
                interpretation,
                ["The probe was not executed; the result does not reflect the state of the target."],
                errorCode));

    private static long ElapsedMilliseconds(DateTimeOffset started, DateTimeOffset ended)
    {
        var elapsed = (ended - started).TotalMilliseconds;
        return elapsed <= 0 ? 0 : (long)Math.Round(elapsed, MidpointRounding.AwayFromZero);
    }

    private readonly record struct ExecutedProbe(ProbeResult Result, bool Cancelled);
}
