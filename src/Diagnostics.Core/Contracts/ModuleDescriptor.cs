// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Diagnostics.Core.Contracts;

public sealed record ModuleDescriptor(
    string Id,
    string Version,
    string DisplayName,
    string Description,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<SensitiveDataType> SensitiveData,
    IReadOnlyList<ProbeDescriptor> Probes);
