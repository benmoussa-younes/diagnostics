// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Diagnostics.IntegrationTests.Support;

internal sealed class ScenarioFixture
{
    public string Name { get; set; } = string.Empty;

    public TargetsFixture Targets { get; set; } = new();

    public LinkFixture Link { get; set; } = new();

    public DnsFixture Dns { get; set; } = new();

    public HttpsFixture Https { get; set; } = new();

    public ExpectedFixture Expected { get; set; } = new();

    public List<string>? SensitiveValues { get; set; }

    public List<string>? RedactedTypes { get; set; }
}

internal sealed class TargetsFixture
{
    public string DnsHost { get; set; } = "localhost";

    public string HttpsUrl { get; set; } = "https://localhost/";
}

internal sealed class LinkFixture
{
    public string Result { get; set; } = "success";

    public string? ErrorCode { get; set; }

    public ObservationFixture? Observation { get; set; }
}

internal sealed class ObservationFixture
{
    public string State { get; set; } = "Connected";

    public string? InterfaceName { get; set; }

    public string? InterfaceType { get; set; }

    public string? ConnectionName { get; set; }

    public string? Ssid { get; set; }

    public string? MacAddress { get; set; }

    public List<string> DnsServers { get; set; } = [];

    public string? Note { get; set; }
}

internal sealed class DnsFixture
{
    public string Result { get; set; } = "success";

    public string? ErrorCode { get; set; }

    public List<string> Addresses { get; set; } = [];
}

internal sealed class HttpsFixture
{
    public string Result { get; set; } = "success";

    public string? ErrorCode { get; set; }

    public int StatusCode { get; set; } = 200;

    public string? ContentType { get; set; } = "text/plain";

    public long BodyBytesRead { get; set; }

    public bool BodyTruncated { get; set; }
}

internal sealed class ExpectedFixture
{
    public Dictionary<string, string> Statuses { get; set; } = [];

    public Dictionary<string, int> Counts { get; set; } = [];

    public string Outcome { get; set; } = string.Empty;

    public bool Cancelled { get; set; }

    public string? ErrorCode { get; set; }

    public long? DurationMs { get; set; }
}

internal sealed class HostileFixture
{
    public string Name { get; set; } = string.Empty;

    public List<string> DnsHosts { get; set; } = [];

    public List<string> HttpsUrls { get; set; } = [];

    public List<string> ProcessArguments { get; set; } = [];
}

internal sealed class ExtraModuleFixture
{
    public string Name { get; set; } = string.Empty;

    public ExtraModuleDescriptorFixture Module { get; set; } = new();

    public List<ExtraProbeFixture> Probes { get; set; } = [];

    public ExtraExpectedFixture Expected { get; set; } = new();
}

internal sealed class ExtraModuleDescriptorFixture
{
    public string Id { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public List<string> Permissions { get; set; } = [];

    public List<string> SensitiveData { get; set; } = [];
}

internal sealed class ExtraProbeFixture
{
    public string Id { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public List<string> Dependencies { get; set; } = [];

    public string Status { get; set; } = "success";
}

internal sealed class ExtraExpectedFixture
{
    public Dictionary<string, string> Statuses { get; set; } = [];

    public string Outcome { get; set; } = string.Empty;

    public int SummarySuccess { get; set; }
}

internal static class FixtureLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static ScenarioFixture Load(string name) => Read<ScenarioFixture>(name);

    public static HostileFixture LoadHostile(string name) => Read<HostileFixture>(name);

    public static ExtraModuleFixture LoadExtraModule(string name) => Read<ExtraModuleFixture>(name);

    private static T Read<T>(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".json");
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<T>(json, Options)
            ?? throw new InvalidOperationException($"Fixture '{name}' could not be read.");
    }
}
