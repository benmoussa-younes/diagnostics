// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Diagnostics.Core.Contracts;

public enum DiagnosticStatus
{
    Success,
    Failure,
    Warning,
    Indeterminate,
    NotTested,
}

public static class DiagnosticStatusExtensions
{
    public const string SuccessValue = "success";

    public const string FailureValue = "failure";

    public const string WarningValue = "warning";

    public const string IndeterminateValue = "indeterminate";

    public const string NotTestedValue = "not_tested";

    public static IReadOnlyList<DiagnosticStatus> All { get; } =
    [
        DiagnosticStatus.Success,
        DiagnosticStatus.Failure,
        DiagnosticStatus.Warning,
        DiagnosticStatus.Indeterminate,
        DiagnosticStatus.NotTested,
    ];

    public static string ToMachineValue(this DiagnosticStatus status) =>
        status switch
        {
            DiagnosticStatus.Success => SuccessValue,
            DiagnosticStatus.Failure => FailureValue,
            DiagnosticStatus.Warning => WarningValue,
            DiagnosticStatus.Indeterminate => IndeterminateValue,
            DiagnosticStatus.NotTested => NotTestedValue,
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    public static string ToLabel(this DiagnosticStatus status) =>
        status switch
        {
            DiagnosticStatus.Success => "Success",
            DiagnosticStatus.Failure => "Failure",
            DiagnosticStatus.Warning => "Warning",
            DiagnosticStatus.Indeterminate => "Indeterminate",
            DiagnosticStatus.NotTested => "Not tested",
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };

    public static bool SatisfiesDependency(this DiagnosticStatus status) =>
        status == DiagnosticStatus.Success;
}
