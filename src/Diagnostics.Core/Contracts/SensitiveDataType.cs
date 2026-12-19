// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Diagnostics.Core.Contracts;

public enum SensitiveDataType
{
    Ssid,
    MacAddress,
    PublicIp,
    DnsServers,
}

public static class SensitiveDataTypeExtensions
{
    public static string ToMachineValue(this SensitiveDataType type) =>
        type switch
        {
            SensitiveDataType.Ssid => "ssid",
            SensitiveDataType.MacAddress => "mac_address",
            SensitiveDataType.PublicIp => "public_ip",
            SensitiveDataType.DnsServers => "dns_servers",
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };

    public static string ToLabel(this SensitiveDataType type) =>
        type switch
        {
            SensitiveDataType.Ssid => "SSID",
            SensitiveDataType.MacAddress => "MAC address",
            SensitiveDataType.PublicIp => "Public IP address",
            SensitiveDataType.DnsServers => "Selected DNS servers",
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };
}
