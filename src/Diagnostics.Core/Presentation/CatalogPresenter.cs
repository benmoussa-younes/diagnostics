// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Mvp.Presenters;
using Diagnostics.Core.Contracts;

namespace Diagnostics.Core.Presentation;

public sealed class CatalogPresenter : PresenterBase<ICatalogView>
{
    private readonly IDiagnosticModuleRegistry _registry;
    private readonly DiagnosticSession _session;

    public CatalogPresenter(ICatalogView view, IDiagnosticModuleRegistry registry, DiagnosticSession session)
        : base(view)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(session);

        _registry = registry;
        _session = session;
        View.ModuleSelected += OnModuleSelected;
    }

    protected override ValueTask OnInitializeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_session.SelectedModuleId is null && _registry.Modules.Count > 0)
        {
            _session.SelectModule(_registry.Modules[0].Descriptor.Id);
        }

        Publish();
        return ValueTask.CompletedTask;
    }

    protected override ValueTask OnDisposeAsync()
    {
        View.ModuleSelected -= OnModuleSelected;
        return ValueTask.CompletedTask;
    }

    public void SelectModule(string moduleId)
    {
        if (_registry.FindModule(moduleId).IsSuccess)
        {
            _session.SelectModule(moduleId);
            Publish();
        }
    }

    private void OnModuleSelected(string moduleId) => SelectModule(moduleId);

    private void Publish()
    {
        var modules = new List<ModuleCatalogItem>(_registry.Modules.Count);

        foreach (var module in _registry.Modules)
        {
            var descriptor = module.Descriptor;
            var probes = new List<ProbeCatalogItem>(descriptor.Probes.Count);

            foreach (var probe in descriptor.Probes)
            {
                probes.Add(new ProbeCatalogItem(
                    probe.Id,
                    probe.Version,
                    probe.Title,
                    probe.Description,
                    probe.Dependencies,
                    probe.Timeout,
                    probe.Essential));
            }

            modules.Add(new ModuleCatalogItem(
                descriptor.Id,
                descriptor.Version,
                descriptor.DisplayName,
                descriptor.Description,
                descriptor.Dependencies,
                descriptor.Permissions,
                descriptor.SensitiveData.Select(item => item.ToLabel()).ToArray(),
                probes));
        }

        View.ShowCatalog(new CatalogSnapshot(modules, _session.SelectedModuleId));
    }
}
