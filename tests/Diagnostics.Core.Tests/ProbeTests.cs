// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Modules.Network;
using Diagnostics.Core.Tests.Fakes;

namespace Diagnostics.Core.Tests;

public sealed class ProbeTests
{
    [Fact]
    public async Task A_connected_link_probe_tags_ssid_mac_and_dns_servers_as_sensitive()
    {
        var reader = TestProbes.ConnectedLink(
            "SecretWifi",
            "AA:BB:CC:DD:EE:FF",
            ["192.168.1.10", "1.1.1.1"]);
        var probe = new LinkProbe(reader);

        var outcome = await probe.ExecuteAsync(new ProbeContext(DiagnosticTargets.Default), CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Success, outcome.Status);
        Assert.Equal("wlan0", outcome.Target);
        Assert.Equal(SensitiveDataType.Ssid, outcome.Measurement.Metrics.Single(m => m.Name == "SSID").Sensitivity);
        Assert.Equal(SensitiveDataType.MacAddress, outcome.Measurement.Metrics.Single(m => m.Name == "MAC address").Sensitivity);
        Assert.Equal(SensitiveDataType.DnsServers, outcome.Measurement.Metrics.Single(m => m.Name == "Selected DNS servers").Sensitivity);
        Assert.DoesNotContain("SecretWifi", outcome.Interpretation, StringComparison.Ordinal);
        Assert.DoesNotContain("AA:BB", outcome.Measurement.Summary, StringComparison.Ordinal);
        Assert.NotEmpty(outcome.Limits);
    }

    [Fact]
    public async Task A_missing_link_is_an_explicit_failure()
    {
        var reader = new MockLinkReader
        {
            Result = Result<LinkObservation>.Success(new LinkObservation(
                LinkState.Unavailable,
                null,
                null,
                null,
                null,
                null,
                [],
                "No Ethernet or Wi-Fi interface detected.")),
        };
        var probe = new LinkProbe(reader);

        var outcome = await probe.ExecuteAsync(new ProbeContext(DiagnosticTargets.Default), CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Failure, outcome.Status);
        Assert.Equal(DiagnosticErrorCodes.LinkAbsent, outcome.ErrorCode);
        Assert.Contains("Ethernet or Wi-Fi", outcome.Measurement.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unavailable_nmcli_tool_is_indeterminate()
    {
        var reader = new MockLinkReader
        {
            Result = Result<LinkObservation>.Failure(new CoreError(
                DiagnosticErrorCodes.ToolUnavailable,
                "absent")),
        };
        var probe = new LinkProbe(reader);

        var outcome = await probe.ExecuteAsync(new ProbeContext(DiagnosticTargets.Default), CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Indeterminate, outcome.Status);
        Assert.Equal(DiagnosticErrorCodes.ToolUnavailable, outcome.ErrorCode);
    }

    [Fact]
    public async Task A_generic_reader_failure_becomes_an_explicit_link_failure()
    {
        var reader = new MockLinkReader
        {
            Result = Result<LinkObservation>.Failure(new CoreError(
                DiagnosticErrorCodes.ToolCommandFailed,
                "command failed")),
        };
        var probe = new LinkProbe(reader);

        var outcome = await probe.ExecuteAsync(new ProbeContext(DiagnosticTargets.Default), CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Failure, outcome.Status);
        Assert.Equal(DiagnosticErrorCodes.ToolCommandFailed, outcome.ErrorCode);
    }

    [Fact]
    public async Task A_transitional_link_is_a_warning()
    {
        var reader = new MockLinkReader
        {
            Result = Result<LinkObservation>.Success(new LinkObservation(
                LinkState.Connecting,
                "eth0",
                "ethernet",
                null,
                null,
                null,
                [])),
        };
        var probe = new LinkProbe(reader);

        var outcome = await probe.ExecuteAsync(new ProbeContext(DiagnosticTargets.Default), CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Warning, outcome.Status);
    }

    [Fact]
    public async Task A_dns_success_tags_public_addresses_and_leaves_private_addresses_untagged()
    {
        var resolver = new MockDnsResolver
        {
            Handler = (_, _) => Task.FromResult(Result<DnsResolution>.Success(
                new DnsResolution(["192.168.1.20", "203.0.113.42"]))),
        };
        var probe = new DnsProbe(resolver);

        var outcome = await probe.ExecuteAsync(
            new ProbeContext(new DiagnosticTargets("localhost", "https://localhost/")),
            CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Success, outcome.Status);
        Assert.Equal("localhost", outcome.Target);
        Assert.Null(outcome.Evidence.Single(item => item.Value == "192.168.1.20").Sensitivity);
        Assert.Equal(SensitiveDataType.PublicIp, outcome.Evidence.Single(item => item.Value == "203.0.113.42").Sensitivity);
        Assert.DoesNotContain("203.0.113.42", outcome.Measurement.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_hostile_dns_target_is_rejected_without_calling_the_resolver()
    {
        var resolver = new MockDnsResolver();
        var probe = new DnsProbe(resolver);

        var outcome = await probe.ExecuteAsync(
            new ProbeContext(new DiagnosticTargets("localhost;id", "https://localhost/")),
            CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Failure, outcome.Status);
        Assert.Equal(DiagnosticErrorCodes.DnsInvalid, outcome.ErrorCode);
        Assert.Equal(0, resolver.CallCount);
    }

    [Fact]
    public async Task A_dns_not_found_failure_is_an_explicit_failure()
    {
        var resolver = new MockDnsResolver
        {
            Handler = (_, _) => Task.FromResult(Result<DnsResolution>.Failure(new CoreError(
                DiagnosticErrorCodes.DnsNotFound,
                "absent"))),
        };
        var probe = new DnsProbe(resolver);

        var outcome = await probe.ExecuteAsync(new ProbeContext(DiagnosticTargets.Default), CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Failure, outcome.Status);
        Assert.Equal(DiagnosticErrorCodes.DnsNotFound, outcome.ErrorCode);
    }

    [Fact]
    public async Task An_unavailable_resolver_is_indeterminate()
    {
        var resolver = new MockDnsResolver
        {
            Handler = (_, _) => Task.FromResult(Result<DnsResolution>.Failure(new CoreError(
                DiagnosticErrorCodes.DnsUnavailable,
                "absent"))),
        };
        var probe = new DnsProbe(resolver);

        var outcome = await probe.ExecuteAsync(new ProbeContext(DiagnosticTargets.Default), CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Indeterminate, outcome.Status);
        Assert.Equal(DiagnosticErrorCodes.DnsUnavailable, outcome.ErrorCode);
    }

    [Fact]
    public async Task An_empty_dns_answer_is_indeterminate()
    {
        var resolver = new MockDnsResolver
        {
            Handler = (_, _) => Task.FromResult(Result<DnsResolution>.Success(new DnsResolution([]))),
        };
        var probe = new DnsProbe(resolver);

        var outcome = await probe.ExecuteAsync(new ProbeContext(DiagnosticTargets.Default), CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Indeterminate, outcome.Status);
    }

    [Fact]
    public async Task An_https_2xx_response_is_a_success()
    {
        var client = new MockHttpsClient();
        var probe = new HttpsProbe(client);

        var outcome = await probe.ExecuteAsync(new ProbeContext(DiagnosticTargets.Default), CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Success, outcome.Status);
        Assert.Equal("200", outcome.Measurement.Metrics.Single(metric => metric.Name == "HTTP status").Value);
        Assert.Equal("https://www.debian.org/", outcome.Target);
    }

    [Fact]
    public async Task An_https_redirect_is_a_warning()
    {
        var client = new MockHttpsClient
        {
            Handler = (_, _) => Task.FromResult(Result<HttpsResponse>.Success(new HttpsResponse(302, null, 0, false))),
        };
        var probe = new HttpsProbe(client);

        var outcome = await probe.ExecuteAsync(new ProbeContext(DiagnosticTargets.Default), CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Warning, outcome.Status);
    }

    [Fact]
    public async Task An_https_4xx_response_is_a_failure()
    {
        var client = new MockHttpsClient
        {
            Handler = (_, _) => Task.FromResult(Result<HttpsResponse>.Success(new HttpsResponse(404, null, 0, false))),
        };
        var probe = new HttpsProbe(client);

        var outcome = await probe.ExecuteAsync(new ProbeContext(DiagnosticTargets.Default), CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Failure, outcome.Status);
        Assert.Equal(DiagnosticErrorCodes.HttpsRequestFailed, outcome.ErrorCode);
    }

    [Fact]
    public async Task A_hostile_or_plain_https_target_is_rejected_without_calling_the_client()
    {
        var client = new MockHttpsClient();
        var probe = new HttpsProbe(client);

        var outcome = await probe.ExecuteAsync(
            new ProbeContext(new DiagnosticTargets("localhost", "http://localhost/")),
            CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Failure, outcome.Status);
        Assert.Equal(DiagnosticErrorCodes.HttpsInvalid, outcome.ErrorCode);
        Assert.Equal(0, client.CallCount);
    }

    [Fact]
    public async Task An_https_transport_error_is_a_failure()
    {
        var client = new MockHttpsClient
        {
            Handler = (_, _) => Task.FromResult(Result<HttpsResponse>.Failure(new CoreError(
                DiagnosticErrorCodes.HttpsRequestFailed,
                "failure"))),
        };
        var probe = new HttpsProbe(client);

        var outcome = await probe.ExecuteAsync(new ProbeContext(DiagnosticTargets.Default), CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Failure, outcome.Status);
        Assert.Equal(DiagnosticErrorCodes.HttpsRequestFailed, outcome.ErrorCode);
    }

    [Fact]
    public async Task An_https_client_timeout_is_indeterminate()
    {
        var client = new MockHttpsClient
        {
            Handler = (_, _) => Task.FromResult(Result<HttpsResponse>.Failure(new CoreError(
                DiagnosticErrorCodes.ToolTimeout,
                "timeout"))),
        };
        var probe = new HttpsProbe(client);

        var outcome = await probe.ExecuteAsync(new ProbeContext(DiagnosticTargets.Default), CancellationToken.None);

        Assert.Equal(DiagnosticStatus.Indeterminate, outcome.Status);
        Assert.Equal(DiagnosticErrorCodes.ToolTimeout, outcome.ErrorCode);
    }
}
