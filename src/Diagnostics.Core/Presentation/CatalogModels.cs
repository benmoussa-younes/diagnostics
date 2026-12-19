// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Views;

namespace Diagnostics.Core.Presentation;

public sealed record ProbeCatalogItem(
    string Id,
    string Version,
    string Title,
    string Description,
    IReadOnlyList<string> Dependencies,
    TimeSpan Timeout,
    bool Essential);

public sealed record ModuleCatalogItem(
    string Id,
    string Version,
    string DisplayName,
    string Description,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<string> SensitiveData,
    IReadOnlyList<ProbeCatalogItem> Probes);

public sealed record CatalogSnapshot(
    IReadOnlyList<ModuleCatalogItem> Modules,
    string? SelectedModuleId);

public interface ICatalogView : IView
{
    event Action<string>? ModuleSelected;

    void ShowCatalog(CatalogSnapshot snapshot);
}
