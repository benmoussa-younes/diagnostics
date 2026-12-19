// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.UI.Hosting;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Reports;

namespace Diagnostics.App;

internal static class DiagnosticCommand
{
    public static async Task<int> RunAsync(
        CoreHost host,
        string version,
        string[] arguments,
        TextWriter output,
        TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        using var root = CompositionRoot.CreateProduction(host, version);
        return await RunAsync(root, arguments, output, error).ConfigureAwait(false);
    }

    internal static async Task<int> RunAsync(
        CompositionRoot root,
        string[] arguments,
        TextWriter output,
        TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        string? dnsOverride = null;
        string? httpsOverride = null;
        string? exportPath = null;
        var printJson = false;

        for (var index = 0; index < arguments.Length; index++)
        {
            var token = arguments[index];

            if (token == "--diagnose")
            {
                continue;
            }

            if (token == "--json")
            {
                printJson = true;
                continue;
            }

            if (token is "--dns" or "--https" or "--export")
            {
                if (index + 1 >= arguments.Length)
                {
                    error.WriteLine($"diagnostics: missing value for {token}");
                    return 2;
                }

                index++;
                var optionValue = arguments[index];

                if (token == "--dns")
                {
                    dnsOverride = optionValue;
                }
                else if (token == "--https")
                {
                    httpsOverride = optionValue;
                }
                else
                {
                    exportPath = optionValue;
                }

                continue;
            }

            error.WriteLine($"diagnostics: unknown option '{token}'");
            return 2;
        }

        var targets = root.SettingsStore.Load();
        targets = new DiagnosticTargets(
            dnsOverride ?? targets.DnsHost,
            httpsOverride ?? targets.HttpsUrl);

        if (root.Registry.Modules.Count == 0)
        {
            error.WriteLine("diagnostics: no module registered");
            return 1;
        }

        var found = root.Registry.Modules[0];
        var run = await root.Engine
            .RunAsync(new DiagnosticRunRequest(found.Descriptor.Id, targets), progress: null, cancellationToken: CancellationToken.None)
            .ConfigureAwait(false);

        if (run.TryGetError(out var runError))
        {
            error.WriteLine($"diagnostics: {runError.Message}");
            return 1;
        }

        var runValue = run.Value;
        var report = await root.ReportBuilder.BuildAsync(runValue, CancellationToken.None).ConfigureAwait(false);
        var stored = await root.ReportStore.SaveLocalAsync(report, CancellationToken.None).ConfigureAwait(false);

        if (stored.IsFailure)
        {
            error.WriteLine($"diagnostics: {stored.Error.Message}");
            return 1;
        }

        if (!printJson)
        {
            output.WriteLine($"local_report={stored.Value}");
            output.WriteLine($"module={report.ModuleId} version={report.ModuleVersion} schema={report.SchemaVersion}");
            output.WriteLine($"outcome={report.Outcome} headline={report.Headline}");
            output.WriteLine(string.Concat(
                "counts success=", report.Summary.Success.ToString(System.Globalization.CultureInfo.InvariantCulture),
                " failure=", report.Summary.Failure.ToString(System.Globalization.CultureInfo.InvariantCulture),
                " warning=", report.Summary.Warning.ToString(System.Globalization.CultureInfo.InvariantCulture),
                " indeterminate=", report.Summary.Indeterminate.ToString(System.Globalization.CultureInfo.InvariantCulture),
                " not_tested=", report.Summary.NotTested.ToString(System.Globalization.CultureInfo.InvariantCulture)));

            foreach (var probe in report.Probes)
            {
                output.WriteLine(
                    $"probe={probe.ProbeId} status={probe.Status} label={probe.StatusLabel} target={probe.Target} duration_ms={probe.DurationMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            }
        }
        else
        {
            output.WriteLine(DiagnosticReportSerializer.Serialize(report));
        }

        if (!string.IsNullOrWhiteSpace(exportPath))
        {
            var masked = root.Masker.Mask(report);
            var saved = await root.ReportStore
                .SaveExportAsync(exportPath, masked, CancellationToken.None)
                .ConfigureAwait(false);

            if (saved.IsFailure)
            {
                error.WriteLine($"diagnostics: {saved.Error.Message}");
                return 1;
            }

            if (printJson)
            {
                error.WriteLine($"export={saved.Value}");
            }
            else
            {
                output.WriteLine($"export={saved.Value}");
            }
        }

        return 0;
    }
}
