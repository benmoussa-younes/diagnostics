// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Diagnostics.Core.Contracts;

public static class DiagnosticErrorCodes
{
    public const string ModuleInvalid = "diagnostics.module_invalid";

    public const string ModuleDuplicate = "diagnostics.module_duplicate";

    public const string ModuleUnknown = "diagnostics.module_unknown";

    public const string ModuleDependencyUnknown = "diagnostics.module_dependency_unknown";

    public const string ProbeDuplicate = "diagnostics.probe_duplicate";

    public const string ProbeUnknown = "diagnostics.probe_unknown";

    public const string ProbeDependencyMissing = "diagnostics.probe_dependency_missing";

    public const string ProbeDependencyCycle = "diagnostics.probe_dependency_cycle";

    public const string TargetInvalid = "diagnostics.target_invalid";

    public const string SettingsUnwritable = "diagnostics.settings_unwritable";

    public const string ReportInvalid = "diagnostics.report_invalid";

    public const string ReportSchemaUnsupported = "diagnostics.report_schema_unsupported";

    public const string ReportTooLarge = "diagnostics.report_too_large";

    public const string ReportUnwritable = "diagnostics.report_unwritable";

    public const string ExportFailed = "diagnostics.export_failed";

    public const string ToolUnavailable = "diagnostics.tool_unavailable";

    public const string ToolTimeout = "diagnostics.tool_timeout";

    public const string ToolOutputTruncated = "diagnostics.tool_output_truncated";

    public const string ToolOutputExcessive = "diagnostics.tool_output_excessive";

    public const string ToolCommandFailed = "diagnostics.tool_command_failed";

    public const string LinkAbsent = "diagnostics.link_absent";

    public const string DnsInvalid = "diagnostics.dns_invalid";

    public const string DnsNotFound = "diagnostics.dns_not_found";

    public const string DnsUnavailable = "diagnostics.dns_unavailable";

    public const string HttpsInvalid = "diagnostics.https_invalid";

    public const string HttpsRequestFailed = "diagnostics.https_request_failed";

    public const string ProbeException = "diagnostics.probe_exception";

    public const string ProbeCancelled = "diagnostics.probe_cancelled";

    public const string ProbeTimeout = "diagnostics.probe_timeout";

    public const string DependencyUnsatisfied = "diagnostics.dependency_unsatisfied";

    public const string NotExecuted = "diagnostics.not_executed";
}
