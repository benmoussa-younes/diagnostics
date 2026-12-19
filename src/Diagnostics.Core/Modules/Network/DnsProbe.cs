// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Core.Results;
using Diagnostics.Core.Contracts;

namespace Diagnostics.Core.Modules.Network;

public sealed class DnsProbe : IDiagnosticProbe
{
    public const string ProbeId = "network.dns";

    public const string ProbeVersion = "0.1.0";

    private static readonly string[] ProbeLimits =
    [
        "Resolution uses the system resolver and its possible cache.",
        "No DNSSEC validation or response provenance check is performed.",
        "The result does not prove that the target service responds.",
    ];

    private readonly IDnsResolver _resolver;

    public DnsProbe(IDnsResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);

        _resolver = resolver;
        Descriptor = new ProbeDescriptor(
            ProbeId,
            ProbeVersion,
            "DNS resolution",
            "Resolves a configurable name with the system resolver.",
            [LinkProbe.ProbeId],
            TimeSpan.FromSeconds(5),
            Essential: true);
    }

    public ProbeDescriptor Descriptor { get; }

    public string ResolveTarget(ProbeContext context) =>
        context.Targets.DnsHost?.Trim() ?? string.Empty;

    public async Task<ProbeOutcome> ExecuteAsync(ProbeContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var validated = DiagnosticTargetValidator.ValidateDnsHost(context.Targets.DnsHost);

        if (validated.IsFailure)
        {
            return new ProbeOutcome(
                DiagnosticStatus.Failure,
                ResolveTarget(context),
                new ProbeMeasurement("Invalid DNS target.", []),
                [],
                validated.Error.Message,
                ProbeLimits,
                DiagnosticErrorCodes.DnsInvalid);
        }

        var host = validated.Value;
        var resolved = await _resolver.ResolveAsync(host, cancellationToken).ConfigureAwait(false);

        if (resolved.TryGetError(out var error))
        {
            return MapFailure(host, error);
        }

        var addresses = resolved.Value.Addresses
            .Where(address => !string.IsNullOrWhiteSpace(address))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (addresses.Length == 0)
        {
            return new ProbeOutcome(
                DiagnosticStatus.Indeterminate,
                host,
                new ProbeMeasurement("Insufficient measurement.", [new MetricItem("Name", host)]),
                [],
                "The system resolver returned no address for this name.",
                ProbeLimits,
                DiagnosticErrorCodes.DnsNotFound);
        }

        var evidence = new List<EvidenceItem>();

        foreach (var address in addresses)
        {
            SensitiveDataType? sensitivity = IsPublicAddress(address) ? SensitiveDataType.PublicIp : null;
            evidence.Add(new EvidenceItem(AddressLabel(address), address, sensitivity));
        }

        evidence.Add(new EvidenceItem("Queried name", host));

        return new ProbeOutcome(
            DiagnosticStatus.Success,
            host,
            new ProbeMeasurement(
                $"Name resolved to {addresses.Length} address(es).",
                [
                    new MetricItem("Name", host),
                    new MetricItem("Resolved addresses", addresses.Length.ToString(CultureInfo.InvariantCulture)),
                ]),
            evidence,
            "The system resolver returned at least one address for this name; this does not prove that the target service responds.",
            ProbeLimits);
    }

    private static bool IsPublicAddress(string value) =>
        IPAddress.TryParse(value, out var address) &&
        DiagnosticTargetValidator.IsPublicAddress(address);

    private static string AddressLabel(string value)
    {
        if (!IPAddress.TryParse(value, out var address))
        {
            return "Address";
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? "IPv6 address"
            : "IPv4 address";
    }

    private static ProbeOutcome MapFailure(string host, CoreError error)
    {
        if (error.Code == DiagnosticErrorCodes.DnsNotFound)
        {
            return new ProbeOutcome(
                DiagnosticStatus.Failure,
                host,
                new ProbeMeasurement("DNS resolution failed.", [new MetricItem("Name", host)]),
                [],
                "The system resolver did not resolve the name.",
                ProbeLimits,
                error.Code);
        }

        if (error.Code == DiagnosticErrorCodes.DnsInvalid)
        {
            return new ProbeOutcome(
                DiagnosticStatus.Failure,
                host,
                new ProbeMeasurement("Invalid DNS target.", [new MetricItem("Name", host)]),
                [],
                "The supplied DNS name is invalid.",
                ProbeLimits,
                error.Code);
        }

        if (error.Code == DiagnosticErrorCodes.DnsUnavailable)
        {
            return new ProbeOutcome(
                DiagnosticStatus.Indeterminate,
                host,
                new ProbeMeasurement("Resolver unavailable.", [new MetricItem("Name", host)]),
                [],
                "The system resolver is unavailable.",
                ProbeLimits,
                error.Code);
        }

        if (error.Code == DiagnosticErrorCodes.ToolTimeout)
        {
            return new ProbeOutcome(
                DiagnosticStatus.Indeterminate,
                host,
                new ProbeMeasurement("Timeout exceeded.", [new MetricItem("Name", host)]),
                [],
                "DNS resolution exceeded the maximum delay.",
                ProbeLimits,
                error.Code);
        }

        return new ProbeOutcome(
            DiagnosticStatus.Failure,
            host,
            new ProbeMeasurement("DNS resolution failed.", [new MetricItem("Name", host)]),
            [],
            "DNS resolution failed.",
            ProbeLimits,
            error.Code);
    }
}
