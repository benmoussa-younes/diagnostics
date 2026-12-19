// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Diagnostics.Core.Contracts;
using Diagnostics.Core.Tests.Fakes;

namespace Diagnostics.Core.Tests;

public sealed class ValidationAndRegistryTests
{
    [Theory]
    [InlineData("localhost")]
    [InlineData("example.invalid")]
    [InlineData("dev-1.lab")]
    public void A_valid_dns_host_is_accepted(string host)
    {
        Assert.True(DiagnosticTargetValidator.ValidateDnsHost(host).IsSuccess);
    }

    [Theory]
    [InlineData("")]
    [InlineData("bad host")]
    [InlineData("host;echo")]
    [InlineData("$(id)")]
    [InlineData("-leading")]
    [InlineData("a..b")]
    [InlineData(".dot")]
    public void A_hostile_or_malformed_dns_host_is_rejected(string host)
    {
        Assert.True(DiagnosticTargetValidator.ValidateDnsHost(host).IsFailure);
    }

    [Theory]
    [InlineData("http://localhost/")]
    [InlineData("https://user:pass@localhost/")]
    [InlineData("https://localhost/bad path")]
    [InlineData("not-a-url")]
    public void An_invalid_https_target_is_rejected(string url)
    {
        Assert.True(DiagnosticTargetValidator.ValidateHttpsUrl(url).IsFailure);
    }

    [Fact]
    public void The_default_targets_are_known_configurable_web_endpoints()
    {
        Assert.Equal("debian.org", DiagnosticTargets.Default.DnsHost);
        Assert.Equal("https://www.debian.org/", DiagnosticTargets.Default.HttpsUrl);
        Assert.True(DiagnosticTargetValidator.ValidateDnsHost(DiagnosticTargets.Default.DnsHost).IsSuccess);
        Assert.True(DiagnosticTargetValidator.ValidateHttpsUrl(DiagnosticTargets.Default.HttpsUrl).IsSuccess);
    }

    [Fact]
    public void A_valid_https_target_is_accepted()
    {
        var result = DiagnosticTargetValidator.ValidateHttpsUrl("https://localhost:8443/health");

        Assert.True(result.IsSuccess);
        Assert.Equal("https://localhost:8443/health", result.Value.AbsoluteUri);
    }

    [Fact]
    public void A_public_ipv4_address_is_classified_as_public()
    {
        Assert.True(DiagnosticTargetValidator.IsPublicAddress(System.Net.IPAddress.Parse("203.0.113.42")));
        Assert.False(DiagnosticTargetValidator.IsPublicAddress(System.Net.IPAddress.Parse("192.168.1.20")));
        Assert.False(DiagnosticTargetValidator.IsPublicAddress(System.Net.IPAddress.Parse("127.0.0.1")));
        Assert.False(DiagnosticTargetValidator.IsPublicAddress(System.Net.IPAddress.Parse("10.0.0.5")));
    }

    [Fact]
    public void The_network_module_descriptor_declares_probes_permissions_and_sensitive_data()
    {
        var module = TestProbes.NetworkModule(new MockLinkReader(), new MockDnsResolver(), new MockHttpsClient());
        var descriptor = module.Descriptor;

        Assert.Equal("network", descriptor.Id);
        Assert.Equal("0.1.0", descriptor.Version);
        Assert.Equal(["network.link", "network.dns", "network.https"], descriptor.Probes.Select(probe => probe.Id).ToArray());
        Assert.Equal(["network.link"], descriptor.Probes[1].Dependencies);
        Assert.Equal(["network.link"], descriptor.Probes[2].Dependencies);
        Assert.NotEmpty(descriptor.Permissions);
        Assert.Contains(SensitiveDataType.Ssid, descriptor.SensitiveData);
        Assert.Contains(SensitiveDataType.MacAddress, descriptor.SensitiveData);
        Assert.Contains(SensitiveDataType.PublicIp, descriptor.SensitiveData);
        Assert.Contains(SensitiveDataType.DnsServers, descriptor.SensitiveData);
    }

    [Fact]
    public void The_registry_registers_a_module_and_finds_its_probes()
    {
        var registry = new ModuleRegistry();
        var module = TestProbes.NetworkModule(new MockLinkReader(), new MockDnsResolver(), new MockHttpsClient());

        var registered = registry.Register(module);

        Assert.True(registered.IsSuccess);
        Assert.True(registry.FindModule("network").IsSuccess);
        Assert.True(registry.FindProbe("network", "network.dns").IsSuccess);
        Assert.True(registry.FindProbe("network", "missing").IsFailure);
        Assert.True(registry.FindModule("missing").IsFailure);
    }

    [Fact]
    public void A_duplicate_module_is_rejected()
    {
        var registry = new ModuleRegistry();
        var module = TestProbes.NetworkModule(new MockLinkReader(), new MockDnsResolver(), new MockHttpsClient());
        registry.Register(module);

        var duplicate = registry.Register(module);

        Assert.True(duplicate.IsFailure);
        Assert.Equal(DiagnosticErrorCodes.ModuleDuplicate, duplicate.Error.Code);
    }

    [Fact]
    public void A_duplicate_probe_id_across_modules_is_rejected()
    {
        var registry = new ModuleRegistry();
        var first = new TestModule("one", "0.1.0", [new MockProbe(TestProbes.Descriptor("shared"))]);
        var second = new TestModule("two", "0.1.0", [new MockProbe(TestProbes.Descriptor("shared"))]);
        registry.Register(first);

        var result = registry.Register(second);

        Assert.True(result.IsFailure);
        Assert.Equal(DiagnosticErrorCodes.ProbeDuplicate, result.Error.Code);
    }

    [Fact]
    public void A_probe_depending_on_an_unknown_probe_is_rejected()
    {
        var registry = new ModuleRegistry();
        var module = new TestModule("bad", "0.1.0", [new MockProbe(TestProbes.Descriptor("a", ["missing"]))]);

        var result = registry.Register(module);

        Assert.True(result.IsFailure);
        Assert.Equal(DiagnosticErrorCodes.ProbeDependencyMissing, result.Error.Code);
    }

    [Fact]
    public void A_cycle_between_probes_is_rejected()
    {
        var registry = new ModuleRegistry();
        var module = new TestModule(
            "cyclic",
            "0.1.0",
            [
                new MockProbe(TestProbes.Descriptor("a", ["b"])),
                new MockProbe(TestProbes.Descriptor("b", ["a"])),
            ]);

        var result = registry.Register(module);

        Assert.True(result.IsFailure);
        Assert.Equal(DiagnosticErrorCodes.ProbeDependencyCycle, result.Error.Code);
    }

    [Fact]
    public void A_module_depending_on_an_unknown_module_is_rejected()
    {
        var registry = new ModuleRegistry();
        var module = new TestModule(
            "child",
            "0.1.0",
            [new MockProbe(TestProbes.Descriptor("p"))],
            dependencies: ["parent"]);

        var result = registry.Register(module);

        Assert.True(result.IsFailure);
        Assert.Equal(DiagnosticErrorCodes.ModuleDependencyUnknown, result.Error.Code);
    }

    [Fact]
    public void An_additional_module_registers_without_modifying_the_registry()
    {
        var registry = new ModuleRegistry();
        registry.Register(TestProbes.NetworkModule(new MockLinkReader(), new MockDnsResolver(), new MockHttpsClient()));
        var extra = new TestModule(
            "extra",
            "0.2.0",
            [new MockProbe(TestProbes.Descriptor("extra.probe"))],
            permissions: ["extra.read"],
            sensitive: [SensitiveDataType.Ssid]);

        var result = registry.Register(extra);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, registry.Modules.Count);
        Assert.True(registry.FindProbe("extra", "extra.probe").IsSuccess);
    }
}
