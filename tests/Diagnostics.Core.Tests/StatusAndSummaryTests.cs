// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Diagnostics.Core.Contracts;
using Diagnostics.Core.Engine;

namespace Diagnostics.Core.Tests;

public sealed class StatusAndSummaryTests
{
    [Fact]
    public void The_five_statuses_expose_stable_machine_values_and_english_labels()
    {
        Assert.Equal(
            [
                ("success", "Success"),
                ("failure", "Failure"),
                ("warning", "Warning"),
                ("indeterminate", "Indeterminate"),
                ("not_tested", "Not tested"),
            ],
            DiagnosticStatusExtensions.All
                .Select(status => (status.ToMachineValue(), status.ToLabel()))
                .ToArray());
    }

    [Fact]
    public void Only_a_successful_probe_satisfies_a_dependency()
    {
        Assert.True(DiagnosticStatus.Success.SatisfiesDependency());
        Assert.False(DiagnosticStatus.Failure.SatisfiesDependency());
        Assert.False(DiagnosticStatus.Warning.SatisfiesDependency());
        Assert.False(DiagnosticStatus.Indeterminate.SatisfiesDependency());
        Assert.False(DiagnosticStatus.NotTested.SatisfiesDependency());
    }

    [Fact]
    public void The_summary_counts_each_of_the_five_statuses()
    {
        var probes = new[]
        {
            Probe("a", DiagnosticStatus.Success),
            Probe("b", DiagnosticStatus.Failure),
            Probe("c", DiagnosticStatus.Warning),
            Probe("d", DiagnosticStatus.Indeterminate),
            Probe("e", DiagnosticStatus.NotTested),
            Probe("f", DiagnosticStatus.Success),
        };

        var summary = DiagnosticSummaryCalculator.Calculate(probes);

        Assert.Equal(new DiagnosticStatusCounts(2, 1, 1, 1, 1), summary.Counts);
        Assert.Equal(6, summary.Counts.Total);
        Assert.Equal(DiagnosticSummaryCalculator.OutcomeFailure, summary.Outcome);
    }

    [Fact]
    public void An_indeterminate_essential_probe_never_claims_everything_is_fine()
    {
        var summary = DiagnosticSummaryCalculator.Calculate(
        [
            Probe("a", DiagnosticStatus.Success),
            Probe("b", DiagnosticStatus.Indeterminate),
        ]);

        Assert.Equal(DiagnosticSummaryCalculator.OutcomeIncomplete, summary.Outcome);
        Assert.DoesNotContain("all good", summary.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Internet successful connectivity", summary.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_not_tested_essential_probe_makes_the_summary_incomplete()
    {
        var summary = DiagnosticSummaryCalculator.Calculate(
        [
            Probe("a", DiagnosticStatus.Success),
            Probe("b", DiagnosticStatus.NotTested),
        ]);

        Assert.Equal(DiagnosticSummaryCalculator.OutcomeIncomplete, summary.Outcome);
        Assert.Equal("Diagnostic incomplete", summary.Headline);
    }

    [Fact]
    public void A_warning_without_failure_is_ambiguous()
    {
        var summary = DiagnosticSummaryCalculator.Calculate([Probe("a", DiagnosticStatus.Warning)]);

        Assert.Equal(DiagnosticSummaryCalculator.OutcomeWarning, summary.Outcome);
        Assert.Equal("Ambiguous result", summary.Headline);
    }

    [Fact]
    public void All_successful_probes_scope_the_result_to_the_tested_perimeter()
    {
        var summary = DiagnosticSummaryCalculator.Calculate(
        [
            Probe("a", DiagnosticStatus.Success),
            Probe("b", DiagnosticStatus.Success),
        ]);

        Assert.Equal(DiagnosticSummaryCalculator.OutcomeSuccess, summary.Outcome);
        Assert.Contains("tested perimeter", summary.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("all good", summary.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_dns_failure_with_successful_https_is_a_failure_without_claiming_internet_connectivity()
    {
        var summary = DiagnosticSummaryCalculator.Calculate(
        [
            Probe("network.link", DiagnosticStatus.Success),
            Probe("network.dns", DiagnosticStatus.Failure),
            Probe("network.https", DiagnosticStatus.Success),
        ]);

        Assert.Equal(DiagnosticSummaryCalculator.OutcomeFailure, summary.Outcome);
        Assert.Equal(1, summary.Counts.Failure);
        Assert.Equal(2, summary.Counts.Success);
        Assert.DoesNotContain("Internet", summary.Headline, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Internet", summary.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("all good", summary.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void An_empty_result_is_incomplete()
    {
        var summary = DiagnosticSummaryCalculator.Calculate([]);

        Assert.Equal(DiagnosticSummaryCalculator.OutcomeIncomplete, summary.Outcome);
        Assert.Equal(0, summary.Counts.Total);
    }

    private static ProbeRunResult Probe(string id, DiagnosticStatus status)
    {
        var descriptor = new ProbeDescriptor(id, "0.1.0", id, id, [], TimeSpan.FromSeconds(1));
        var result = new ProbeResult(
            ProbeResult.CurrentResultVersion,
            id,
            status,
            id,
            1,
            new ProbeMeasurement("measurement", []),
            [],
            "interpretation",
            []);
        return new ProbeRunResult(descriptor, result);
    }
}
