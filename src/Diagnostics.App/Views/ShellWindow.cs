// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Threading;
using Core.Diagnostics;
using Core.Mvp.Presenters;
using Core.Platform.Linux;
using Core.UI.Chrome;
using Core.UI.Dialogs;
using Core.UI.Hosting;
using Core.UI.Preferences;
using Core.Mvp.Services;
using Diagnostics.Core.Presentation;

namespace Diagnostics.App.Views;

internal sealed class ShellWindow : IAsyncDisposable
{
    private readonly CoreHost _host;
    private readonly CompositionRoot _root;
    private readonly AppearanceService _appearance;
    private readonly CatalogPresenter _catalogPresenter;
    private readonly SummaryPresenter _summaryPresenter;
    private readonly DetailPresenter _detailPresenter;
    private readonly ReportPresenter _reportPresenter;
    private readonly HistoryPresenter _historyPresenter;
    private readonly DiagnosticsShellView _shell;
    private bool _started;
    private bool _disposed;

    public ShellWindow(CoreHost host, CompositionRoot root, string version)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);

        _host = host;
        _root = root;
        var atomicFiles = new LinuxAtomicFileWriterFactory();
        var fileSystem = new LinuxFileSystemAdapter();
        _appearance = new AppearanceService(new JsonAppearanceStore(
            host.Paths.StateFile("preferences.json"),
            atomicFiles,
            fileSystem));

        Window = host.CreateWindow();
        Window.Title = "Diagnostics";
        Window.Width = 1280;
        Window.Height = 800;
        Window.MinWidth = 1040;
        Window.MinHeight = 640;
        Window.CloseBehavior = CloseBehavior.Quit;
        Window.SetAbout(CreateAboutInfo(version));
        Window.SetAppearance(_appearance);

        var catalogView = new CatalogView();
        var summaryView = new SummaryView();
        var detailView = new DetailView();
        var reportView = new ReportView();
        var historyView = new HistoryView();
        _shell = new DiagnosticsShellView(catalogView, summaryView, detailView, reportView, historyView);
        _shell.SetModules(root.Registry.Modules
            .Select(module => new SidebarModule(
                module.Descriptor.Id,
                module.Descriptor.DisplayName,
                $"{module.Descriptor.Probes.Count} checks · read-only"))
            .ToArray());
        _shell.ModuleRequested += moduleId => _root.Session.SelectModule(moduleId);
        catalogView.ModuleSelected += _ => _shell.ShowModulePage();
        historyView.RunSelected += _ => _shell.ShowModulePage();
        _root.Session.Changed += OnSessionChanged;
        _shell.SetInspectorVisible(_root.Session.SelectedProbeId is not null);

        _catalogPresenter = new CatalogPresenter(catalogView, root.Registry, root.Session);
        _summaryPresenter = new SummaryPresenter(
            summaryView,
            root.Registry,
            root.Engine,
            root.Session,
            root.SettingsStore,
            root.ReportBuilder,
            root.ReportStore,
            root.Clock);
        _detailPresenter = new DetailPresenter(detailView, root.Registry, root.Session);
        _reportPresenter = new ReportPresenter(
            reportView,
            root.Session,
            root.Masker,
            Window.Files,
            root.ReportStore,
            root.Clock);
        _historyPresenter = new HistoryPresenter(historyView, root.ReportStore, root.Session, root.Clock);

        Window.Navigation.Push("Diagnostics", "Read-only · System checks", _shell);

        if (_root.Registry.Modules.Count > 0)
        {
            _root.Session.SelectModule(_root.Registry.Modules[0].Descriptor.Id);
        }
        Window.Opened += OnOpened;
        _host.QuitRequested += OnQuitRequested;
    }

    public CoreWindow Window { get; }

    internal static AboutInfo CreateAboutInfo(string version) => new(
        "Diagnostics",
        version,
        "Copyright (C) 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>\n\nModular read-only diagnostic application for Debian and GNOME. It measures and explains problems without repairing them.",
        new Uri("https://github.com/benmoussa-younes/diagnostics"),
        "GNU GPL v3.0 or later",
        new Uri("https://www.gnu.org/licenses/gpl-3.0.html"));

    public void ApplyAppearance()
    {
        try
        {
            _appearance.Apply();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _host.Logger.Log(LogLevel.Warning, "The appearance preference could not be applied.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _host.QuitRequested -= OnQuitRequested;
        _root.Session.Changed -= OnSessionChanged;
        await DeactivateAndDisposeAsync(_catalogPresenter).ConfigureAwait(true);
        await DeactivateAndDisposeAsync(_summaryPresenter).ConfigureAwait(true);
        await DeactivateAndDisposeAsync(_detailPresenter).ConfigureAwait(true);
        await DeactivateAndDisposeAsync(_reportPresenter).ConfigureAwait(true);
        await DeactivateAndDisposeAsync(_historyPresenter).ConfigureAwait(true);
    }

    private void OnOpened(object? sender, EventArgs e) => _ = InitializeAsync();

    private void OnSessionChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            _shell.SetInspectorVisible(_root.Session.SelectedProbeId is not null);
            return;
        }

        Dispatcher.UIThread.Post(() => _shell.SetInspectorVisible(_root.Session.SelectedProbeId is not null));
    }


    private async ValueTask OnQuitRequested()
    {
        await DisposeAsync().ConfigureAwait(true);
    }

    private async Task InitializeAsync()
    {
        if (_started || _disposed)
        {
            return;
        }

        _started = true;

        try
        {
            await _catalogPresenter.InitializeAsync().ConfigureAwait(true);
            await _catalogPresenter.ActivateAsync().ConfigureAwait(true);
            await _summaryPresenter.InitializeAsync().ConfigureAwait(true);
            await _summaryPresenter.ActivateAsync().ConfigureAwait(true);
            await _detailPresenter.InitializeAsync().ConfigureAwait(true);
            await _detailPresenter.ActivateAsync().ConfigureAwait(true);
            await _reportPresenter.InitializeAsync().ConfigureAwait(true);
            await _reportPresenter.ActivateAsync().ConfigureAwait(true);
            await _historyPresenter.InitializeAsync().ConfigureAwait(true);
            await _historyPresenter.ActivateAsync().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            _host.Logger.Log(LogLevel.Error, $"presenter initialization failed: {exception.GetType().Name}.");
        }
    }

    private static async ValueTask DeactivateAndDisposeAsync(IPresenter presenter)
    {
        try
        {
            await presenter.DeactivateAsync().ConfigureAwait(true);
        }
        catch (Exception)
        {
        }

        await presenter.DisposeAsync().ConfigureAwait(true);
    }
}
