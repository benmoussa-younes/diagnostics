// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Core.UI.Hosting;
using Diagnostics.App.Views;

namespace Diagnostics.App;

public partial class App : CoreApplication
{
    protected override string ApplicationId => Program.ApplicationId;

    public override void Initialize()
    {
        base.Initialize();
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        ShellWindow? shell = null;

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
            Program.Host is { } host)
        {
            host.Attach(this);
            var root = CompositionRoot.CreateProduction(host, Program.Version);
            var ownedShell = new ShellWindow(host, root, Program.Version);
            shell = ownedShell;
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.MainWindow = ownedShell.Window;

            var shuttingDown = false;

            async Task ShutdownAsync()
            {
                if (shuttingDown)
                {
                    return;
                }

                shuttingDown = true;
                await ownedShell.DisposeAsync().ConfigureAwait(true);
                root.Dispose();
                await host.ShutdownAsync().ConfigureAwait(true);
                desktop.Shutdown();
            }

            ownedShell.Window.QuitRequested += () => new ValueTask(ShutdownAsync());
            ownedShell.Window.Closed += (_, _) => _ = ShutdownAsync();
            host.ActivationRequested += () => Dispatcher.UIThread.Post(() =>
            {
                if (!shuttingDown)
                {
                    ownedShell.Window.ShowWindow();
                }
            });
            host.Activated += _ => Dispatcher.UIThread.Post(() =>
            {
                if (!shuttingDown)
                {
                    ownedShell.Window.ShowWindow();
                }
            });
        }

        shell?.ApplyAppearance();
    }
}
