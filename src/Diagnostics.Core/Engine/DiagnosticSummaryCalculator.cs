// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Diagnostics.Core.Contracts;

namespace Diagnostics.Core.Engine;

public static class DiagnosticSummaryCalculator
{
    public const string OutcomeSuccess = "success";

    public const string OutcomeFailure = "failure";

    public const string OutcomeWarning = "warning";

    public const string OutcomeIncomplete = "incomplete";

    public static DiagnosticSummary Calculate(IReadOnlyList<ProbeRunResult> probes)
    {
        ArgumentNullException.ThrowIfNull(probes);

        var success = 0;
        var failure = 0;
        var warning = 0;
        var indeterminate = 0;
        var notTested = 0;

        foreach (var probe in probes)
        {
            switch (probe.Result.Status)
            {
                case DiagnosticStatus.Success:
                    success++;
                    break;
                case DiagnosticStatus.Failure:
                    failure++;
                    break;
                case DiagnosticStatus.Warning:
                    warning++;
                    break;
                case DiagnosticStatus.Indeterminate:
                    indeterminate++;
                    break;
                case DiagnosticStatus.NotTested:
                    notTested++;
                    break;
            }
        }

        var counts = new DiagnosticStatusCounts(success, failure, warning, indeterminate, notTested);
        var hasIncomplete = indeterminate > 0 || notTested > 0;

        if (failure > 0)
        {
            var detail = hasIncomplete
                ? "At least one probe failed and some probes are indeterminate or not tested. The diagnostic is incomplete."
                : "At least one probe failed. This result does not go beyond the tested probes.";
            return new DiagnosticSummary(counts, OutcomeFailure, "Failure detected", detail);
        }

        if (hasIncomplete)
        {
            return new DiagnosticSummary(
                counts,
                OutcomeIncomplete,
                "Diagnostic incomplete",
                "Some probes are indeterminate or not tested; no global conclusion is possible.");
        }

        if (warning > 0)
        {
            return new DiagnosticSummary(
                counts,
                OutcomeWarning,
                "Ambiguous result",
                "At least one probe returned an ambiguous result; no global conclusion is possible.");
        }

        if (counts.Total > 0 && success == counts.Total)
        {
            return new DiagnosticSummary(
                counts,
                OutcomeSuccess,
                "Executed probes succeeded",
                "All executed probes succeeded. This result covers only the tested perimeter and does not guarantee overall network health.");
        }

        return new DiagnosticSummary(
            counts,
            OutcomeIncomplete,
            "Diagnostic incomplete",
            "No probe was executed; no conclusion is possible.");
    }
}
