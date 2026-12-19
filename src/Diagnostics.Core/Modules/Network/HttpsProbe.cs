// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Diagnostics.Core.Contracts;

namespace Diagnostics.Core.Modules.Network;

public sealed class HttpsProbe : IDiagnosticProbe
{
    public const string ProbeId = "network.https";

    public const string ProbeVersion = "0.1.0";

    private static readonly string[] ProbeLimits =
    [
        "The test performs a single HTTPS request; redirects are not followed.",
        "The body is only read up to the 16384-byte limit and its content is not analysed.",
        "The result does not prove that the delivered service is safe or compliant beyond this request.",
    ];

    private readonly IHttpsClient _client;

    public HttpsProbe(IHttpsClient client)
    {
        ArgumentNullException.ThrowIfNull(client);

        _client = client;
        Descriptor = new ProbeDescriptor(
            ProbeId,
            ProbeVersion,
            "HTTPS contact",
            "Contacts a configurable URL with a maximum delay.",
            [LinkProbe.ProbeId],
            TimeSpan.FromSeconds(8),
            Essential: true);
    }

    public ProbeDescriptor Descriptor { get; }

    public string ResolveTarget(ProbeContext context) =>
        context.Targets.HttpsUrl?.Trim() ?? string.Empty;

    public async Task<ProbeOutcome> ExecuteAsync(ProbeContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var validated = DiagnosticTargetValidator.ValidateHttpsUrl(context.Targets.HttpsUrl);

        if (validated.IsFailure)
        {
            return new ProbeOutcome(
                DiagnosticStatus.Failure,
                ResolveTarget(context),
                new ProbeMeasurement("Invalid HTTPS URL.", []),
                [],
                validated.Error.Message,
                ProbeLimits,
                DiagnosticErrorCodes.HttpsInvalid);
        }

        var uri = validated.Value;
        var target = uri.AbsoluteUri;
        var response = await _client.GetAsync(uri, cancellationToken).ConfigureAwait(false);

        if (response.TryGetError(out var error))
        {
            if (error.Code == DiagnosticErrorCodes.ToolTimeout)
            {
                return new ProbeOutcome(
                    DiagnosticStatus.Indeterminate,
                    target,
                    new ProbeMeasurement("Timeout exceeded.", []),
                    [new EvidenceItem("Tested URL", target)],
                    "The HTTPS request exceeded the maximum delay.",
                    ProbeLimits,
                    error.Code);
            }

            return new ProbeOutcome(
                DiagnosticStatus.Failure,
                target,
                new ProbeMeasurement("HTTPS request failed.", []),
                [new EvidenceItem("Tested URL", target)],
                "The HTTPS request did not complete: transport, resolution or TLS validation error.",
                ProbeLimits,
                error.Code);
        }

        var value = response.Value;
        var code = value.StatusCode;
        var metrics = new List<MetricItem>
        {
            new("HTTP status", code.ToString(CultureInfo.InvariantCulture)),
            new("Content type", string.IsNullOrWhiteSpace(value.ContentType) ? "not provided" : value.ContentType),
            new("Body bytes read", value.BodyBytesRead.ToString(CultureInfo.InvariantCulture)),
            new("Body truncated", value.BodyTruncated ? "yes" : "no"),
        };
        var evidence = new List<EvidenceItem>
        {
            new("Tested URL", target),
            new("HTTP code", code.ToString(CultureInfo.InvariantCulture)),
            new("TLS validation", "default HTTP client validation"),
        };

        if (code is >= 200 and <= 299)
        {
            return new ProbeOutcome(
                DiagnosticStatus.Success,
                target,
                new ProbeMeasurement($"HTTPS response received (HTTP {code}).", metrics),
                evidence,
                "The server returned an HTTP 2xx status over HTTPS; this validates neither the content nor the service security configuration.",
                ProbeLimits);
        }

        if (code is >= 300 and <= 399)
        {
            return new ProbeOutcome(
                DiagnosticStatus.Warning,
                target,
                new ProbeMeasurement($"HTTP redirect {code} not followed.", metrics),
                evidence,
                "The server returned a redirect that was not followed; the test does not conclude on the destination.",
                ProbeLimits);
        }

        if (code is >= 400 and <= 599)
        {
            return new ProbeOutcome(
                DiagnosticStatus.Failure,
                target,
                new ProbeMeasurement($"Negative HTTP response ({code}).", metrics),
                evidence,
                "The server explicitly returned an HTTP error status.",
                ProbeLimits,
                DiagnosticErrorCodes.HttpsRequestFailed);
        }

        return new ProbeOutcome(
            DiagnosticStatus.Warning,
            target,
            new ProbeMeasurement($"Unexpected HTTP response ({code}).", metrics),
            evidence,
            "The received HTTP status is outside the usual ranges; the result is ambiguous.",
            ProbeLimits);
    }
}
