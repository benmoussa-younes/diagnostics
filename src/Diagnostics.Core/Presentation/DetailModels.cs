// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Views;

namespace Diagnostics.Core.Presentation;

public sealed record DetailMetric(string Name, string Value, bool IsSensitive);

public sealed record DetailEvidence(string Label, string Value, bool IsSensitive);

public sealed record DetailSnapshot(
    string ProbeId,
    string Title,
    string Description,
    string? StatusValue,
    string StatusLabel,
    string Target,
    long DurationMilliseconds,
    string MeasurementSummary,
    IReadOnlyList<DetailMetric> Metrics,
    IReadOnlyList<DetailEvidence> Evidence,
    string Interpretation,
    IReadOnlyList<string> Limits,
    IReadOnlyList<string> Dependencies,
    bool Essential,
    string? ErrorCode,
    string? PlaceholderMessage);

public interface IDetailView : IView
{
    void ShowDetail(DetailSnapshot snapshot);
}
