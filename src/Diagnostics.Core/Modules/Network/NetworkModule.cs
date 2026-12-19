// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Diagnostics.Core.Contracts;

namespace Diagnostics.Core.Modules.Network;

public sealed class NetworkModule : IDiagnosticModule
{
    public const string ModuleId = "network";

    public const string ModuleVersion = "0.1.0";

    public NetworkModule(LinkProbe linkProbe, DnsProbe dnsProbe, HttpsProbe httpsProbe)
    {
        ArgumentNullException.ThrowIfNull(linkProbe);
        ArgumentNullException.ThrowIfNull(dnsProbe);
        ArgumentNullException.ThrowIfNull(httpsProbe);

        Probes = [linkProbe, dnsProbe, httpsProbe];
        Descriptor = new ModuleDescriptor(
            ModuleId,
            ModuleVersion,
            "Network",
            "Probes the NetworkManager link, system DNS resolution and a configurable HTTPS endpoint.",
            [],
            ["network.observe", "process.execute.nmcli", "network.resolve", "network.https"],
            [
                SensitiveDataType.Ssid,
                SensitiveDataType.MacAddress,
                SensitiveDataType.PublicIp,
                SensitiveDataType.DnsServers,
            ],
            [linkProbe.Descriptor, dnsProbe.Descriptor, httpsProbe.Descriptor]);
    }

    public ModuleDescriptor Descriptor { get; }

    public IReadOnlyList<IDiagnosticProbe> Probes { get; }
}
