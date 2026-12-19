// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Diagnostics.Core.Reports;

public sealed record EnvironmentInfo(string? DebianVersion, string? KernelVersion, string? NetworkManagerVersion);

public interface IEnvironmentInfoProvider
{
    Task<EnvironmentInfo> ReadAsync(CancellationToken cancellationToken = default);
}
