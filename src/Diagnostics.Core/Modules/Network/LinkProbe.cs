// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Diagnostics.Core.Contracts;

namespace Diagnostics.Core.Modules.Network;

public sealed class LinkProbe : IDiagnosticProbe
{
    public const string ProbeId = "network.link";

    public const string ProbeVersion = "0.1.0";

    private static readonly string[] ProbeLimits =
    [
        "Single point-in-time read of NetworkManager state; it does not cover addresses, routes, gateway, Wi-Fi signal or Internet access.",
        "The link may change immediately after the measurement.",
    ];

    private readonly INetworkManagerLinkReader _reader;

    public LinkProbe(INetworkManagerLinkReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        _reader = reader;
        Descriptor = new ProbeDescriptor(
            ProbeId,
            ProbeVersion,
            "Network link",
            "Reads the state of the Ethernet or Wi-Fi interface through NetworkManager.",
            [],
            TimeSpan.FromSeconds(5),
            Essential: true);
    }

    public ProbeDescriptor Descriptor { get; }

    public string ResolveTarget(ProbeContext context) => "NetworkManager (Ethernet/Wi-Fi)";

    public async Task<ProbeOutcome> ExecuteAsync(ProbeContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var read = await _reader.ReadAsync(cancellationToken).ConfigureAwait(false);

        if (read.TryGetError(out var error))
        {
            return MapFailure(error);
        }

        var observation = read.Value;
        var target = string.IsNullOrWhiteSpace(observation.InterfaceName)
            ? "NetworkManager (Ethernet/Wi-Fi)"
            : observation.InterfaceName;
        var metrics = BuildMetrics(observation);
        var evidence = new List<EvidenceItem>
        {
            new("Tool", "NetworkManager (nmcli)"),
            new("Observed state", StateLabel(observation.State)),
        };

        if (observation.ConnectionName is { Length: > 0 } connection)
        {
            evidence.Add(new EvidenceItem("NetworkManager connection", connection, SensitiveDataType.Ssid));
        }

        if (observation.Note is { Length: > 0 } note)
        {
            evidence.Add(new EvidenceItem("Note", note));
        }

        if (observation.State == LinkState.Connected)
        {
            var summary = string.IsNullOrWhiteSpace(observation.InterfaceName)
                ? "Network link active."
                : $"Link active on {observation.InterfaceName} ({observation.InterfaceType ?? "unknown type"}).";

            return new ProbeOutcome(
                DiagnosticStatus.Success,
                target,
                new ProbeMeasurement(summary, metrics),
                evidence,
                "NetworkManager reports a connected Ethernet or Wi-Fi interface; this does not prove Internet access or link quality.",
                ProbeLimits);
        }

        if (observation.State == LinkState.Connecting)
        {
            return new ProbeOutcome(
                DiagnosticStatus.Warning,
                target,
                new ProbeMeasurement("Link is being established or torn down.", metrics),
                evidence,
                "The link state is transient; a later measurement is required.",
                ProbeLimits);
        }

        return new ProbeOutcome(
            DiagnosticStatus.Failure,
            target,
            new ProbeMeasurement(observation.Note ?? "No active Ethernet or Wi-Fi link.", metrics),
            evidence,
            "NetworkManager reports no connected Ethernet or Wi-Fi interface.",
            ProbeLimits,
            DiagnosticErrorCodes.LinkAbsent);
    }

    private static List<MetricItem> BuildMetrics(LinkObservation observation)
    {
        var metrics = new List<MetricItem>();

        if (!string.IsNullOrWhiteSpace(observation.InterfaceName))
        {
            metrics.Add(new MetricItem("Interface", observation.InterfaceName));
        }

        if (!string.IsNullOrWhiteSpace(observation.InterfaceType))
        {
            metrics.Add(new MetricItem("Type", observation.InterfaceType));
        }

        metrics.Add(new MetricItem("State", StateLabel(observation.State)));

        if (!string.IsNullOrWhiteSpace(observation.Ssid))
        {
            metrics.Add(new MetricItem("SSID", observation.Ssid, SensitiveDataType.Ssid));
        }

        if (!string.IsNullOrWhiteSpace(observation.MacAddress))
        {
            metrics.Add(new MetricItem("MAC address", observation.MacAddress, SensitiveDataType.MacAddress));
        }

        if (observation.DnsServers.Count > 0)
        {
            metrics.Add(new MetricItem(
                "Selected DNS servers",
                string.Join(", ", observation.DnsServers),
                SensitiveDataType.DnsServers));
        }

        return metrics;
    }

    private static ProbeOutcome MapFailure(CoreError error)
    {
        if (error.Code == DiagnosticErrorCodes.ToolUnavailable)
        {
            return Failure(
                DiagnosticStatus.Indeterminate,
                "Tool unavailable.",
                "NetworkManager (nmcli) is unavailable on this system.",
                error.Code);
        }

        if (error.Code == DiagnosticErrorCodes.ToolTimeout)
        {
            return Failure(
                DiagnosticStatus.Indeterminate,
                "Timeout exceeded.",
                "The NetworkManager read exceeded the maximum delay.",
                error.Code);
        }

        if (error.Code is DiagnosticErrorCodes.ToolOutputTruncated or DiagnosticErrorCodes.ToolOutputExcessive)
        {
            return Failure(
                DiagnosticStatus.Indeterminate,
                "Excessive output.",
                "The nmcli output reached the read limit; the measurement is incomplete.",
                error.Code);
        }

        return Failure(
            DiagnosticStatus.Failure,
            "NetworkManager read failed.",
            "Reading the NetworkManager state failed.",
            error.Code);
    }

    private static ProbeOutcome Failure(
        DiagnosticStatus status,
        string summary,
        string interpretation,
        string errorCode) =>
        new(
            status,
            "NetworkManager (Ethernet/Wi-Fi)",
            new ProbeMeasurement(summary, []),
            [],
            interpretation,
            ProbeLimits,
            errorCode);

    private static string StateLabel(LinkState state) =>
        state switch
        {
            LinkState.Connected => "Connected",
            LinkState.Connecting => "Transitioning",
            LinkState.Disconnected => "Disconnected",
            LinkState.Unavailable => "Unavailable",
            _ => "Unknown",
        };
}
