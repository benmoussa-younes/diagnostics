// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Diagnostics.Core.Contracts;

public sealed record EvidenceItem(string Label, string Value, SensitiveDataType? Sensitivity = null);

public sealed record MetricItem(string Name, string Value, SensitiveDataType? Sensitivity = null);

public sealed record ProbeMeasurement(string Summary, IReadOnlyList<MetricItem> Metrics)
{
    public static ProbeMeasurement Empty { get; } = new("No measurement.", []);
}
