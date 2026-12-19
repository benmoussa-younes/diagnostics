// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using Core.Platform.Linux;
using Core.UI.Adwaita;
using Core.UI.Hosting;
using Diagnostics.App;
using Diagnostics.App.Views;
using Diagnostics.IntegrationTests.Support;

namespace Diagnostics.IntegrationTests;

public sealed class UiThemingIntegrationTests
{
    [Fact]
    public async Task The_application_uses_only_the_default_core_ui_theme_resources_and_styles()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var application = Application.Current;

            Assert.NotNull(application);
            Assert.True(application.TryFindResource("PageBrush", ThemeVariant.Light, out var lightPage));
            Assert.IsAssignableFrom<IBrush>(lightPage);
            Assert.True(application.TryFindResource("AccentBrush", ThemeVariant.Dark, out var darkAccent));
            Assert.IsAssignableFrom<IBrush>(darkAccent);
            Assert.IsAssignableFrom<IBrush>(ThemeResources.ResolveBrush("PageBrush"));
            Assert.Contains(application.Styles, style => style is FluentTheme);
            Assert.Contains(application.Resources.MergedDictionaries, dictionary => dictionary is global::Core.UI.Themes.VerdantResources);
            Assert.Contains(
                application.Styles,
                style => style.GetType().FullName == "Core.UI.Themes.VerdantStyles");
            Assert.DoesNotContain(
                application.Styles,
                style => style.GetType().Namespace?.StartsWith("Diagnostics", StringComparison.Ordinal) == true);
            Assert.DoesNotContain(
                application.Resources.MergedDictionaries,
                dictionary => dictionary.GetType().Namespace?.StartsWith("Diagnostics", StringComparison.Ordinal) == true);
            Assert.DoesNotContain(
                application.Styles.OfType<StyleInclude>(),
                include => include.Source?.OriginalString.Contains("Diagnostics", StringComparison.OrdinalIgnoreCase) == true);
        });
    }

    [Fact]
    public async Task The_generic_views_expose_keyboard_accessible_controls_with_clear_action_labels()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            Inspect(
                new SummaryView(),
                controls =>
                {
                    var buttons = controls.OfType<Button>().ToArray();
                    var run = buttons.Single(button => Equals(button.Content, "Run check"));
                    var stop = buttons.Single(button => Equals(button.Content, "Stop"));
                    var edit = buttons.Single(button => Equals(button.Content, "Edit targets"));
                    Assert.False(stop.IsVisible);
                    Assert.True(run.Focusable);
                    Assert.True(edit.Focusable);
                    Assert.Equal("Run check", AutomationProperties.GetName(run));
                    Assert.Equal("Stop running check", AutomationProperties.GetName(stop));
                    Assert.Equal("Edit targets", AutomationProperties.GetName(edit));
                    var inputs = controls.OfType<TextBox>().ToArray();
                    Assert.Contains(inputs, box => AutomationProperties.GetName(box) == "DNS name to resolve");
                    Assert.Contains(inputs, box => AutomationProperties.GetName(box) == "HTTPS URL to contact");
                });
            Inspect(
                new ReportView(),
                controls =>
                {
                    var export = controls.OfType<Button>().Single(button => Equals(button.Content, "Export masked report"));
                    Assert.False(export.IsEnabled);
                    Assert.True(export.Focusable);
                    Assert.Equal("Export masked report", AutomationProperties.GetName(export));
                });
            Inspect(
                new CatalogView(),
                controls => Assert.Contains(controls, control => control is ScrollViewer));
            Inspect(
                new DetailView(),
                controls => Assert.Contains(controls, control => control is TextBlock));
            var shell = new DiagnosticsShellView(new CatalogView(), new SummaryView(), new DetailView(), new ReportView(), new HistoryView());
            shell.SetModules([new SidebarModule("network", "Network", "3 checks · read-only")]);
            Inspect(
                shell,
                controls =>
                {
                    var names = controls.OfType<Button>()
                        .Select(button => AutomationProperties.GetName(button))
                        .ToArray();
                    Assert.Contains("Open module catalog", names);
                    Assert.Contains("Open Network module", names);
                    Assert.Contains("Open local report", names);
                    Assert.Contains("Clear run history", names);
                });
        });
    }

    [Fact]
    public async Task The_shell_window_composes_the_core_window_and_the_four_generic_screens()
    {
        using var temp = new TempDirectory("shell");
        var fixture = FixtureLoader.Load("connected");
        var config = Path.Combine(temp.Path, "config");
        var state = Path.Combine(temp.Path, "state");
        var home = Path.Combine(temp.Path, "home");
        Directory.CreateDirectory(config);
        Directory.CreateDirectory(state);
        Directory.CreateDirectory(home);
        var environment = new XdgEnvironment(home, config, state, null, null, null, null, null);
        var created = CoreHost.Create(new CoreHostOptions(
            "benmoussa",
            "diagnostics",
            SingleInstance: false,
            Platform: LinuxPlatform.Create(new XdgPathResolver(environment)),
            IncludeUserInSingleInstanceName: false));
        Assert.True(created.IsSuccess);
        var host = created.Value;
        using var root = new CompositionRoot(
            host.Paths.ConfigDirectory,
            host.Paths.StateDirectory,
            new ScriptedProcessRunner(),
            new ScriptedDnsResolver(fixture),
            new ScriptedHttpsClient(fixture),
            new FakeIntegrationClock(),
            new FixedEnvironment(),
            new LinuxAtomicFileWriterFactory(),
            new LinuxFileSystemAdapter(),
            "0.1.0");

        try
        {
            await HeadlessTestSession.RunAsync(async () =>
            {
                await using var shell = new ShellWindow(host, root, "0.1.0");

                Assert.Equal("Diagnostics", shell.Window.Title);
                Assert.NotNull(shell.Window.Navigation.Active);
                Assert.Equal("Diagnostics", shell.Window.CurrentSnapshot?.Title);
                await shell.DisposeAsync();
            });
        }
        finally
        {
            await host.ShutdownAsync();
        }
    }

    [Fact]
    public async Task The_application_uses_the_benmoussa_vendor_namespace_for_xdg_paths()
    {
        Assert.Equal("benmoussa", Program.Vendor);
        Assert.Equal("diagnostics", Program.Application);

        using var temp = new TempDirectory("xdg-vendor");
        var home = Path.Combine(temp.Path, "home");
        var config = Path.Combine(temp.Path, "config");
        var state = Path.Combine(temp.Path, "state");
        Directory.CreateDirectory(home);
        Directory.CreateDirectory(config);
        Directory.CreateDirectory(state);
        var environment = new XdgEnvironment(home, config, state, null, null, null, null, null);
        var created = CoreHost.Create(new CoreHostOptions(
            Program.Vendor,
            Program.Application,
            SingleInstance: false,
            Platform: LinuxPlatform.Create(new XdgPathResolver(environment)),
            IncludeUserInSingleInstanceName: false));
        Assert.True(created.IsSuccess);
        var host = created.Value;

        try
        {
            Assert.Equal(Path.Combine(config, "benmoussa", "diagnostics"), host.Paths.ConfigDirectory);
            Assert.Equal(Path.Combine(state, "benmoussa", "diagnostics"), host.Paths.StateDirectory);
        }
        finally
        {
            await host.ShutdownAsync();
        }
    }

    [Fact]
    public void The_about_dialog_attributes_the_gpl_license()
    {
        var info = ShellWindow.CreateAboutInfo("0.1.0");

        Assert.Equal("Diagnostics", info.ProductName);
        Assert.Equal("GNU GPL v3.0 or later", info.LicenseName);
        Assert.Equal(new Uri("https://www.gnu.org/licenses/gpl-3.0.html"), info.LicenseUrl);
        Assert.DoesNotContain("LGPL", info.LicenseName, StringComparison.Ordinal);
        Assert.DoesNotContain("Lesser", info.Notice, StringComparison.Ordinal);
    }

    private static void Inspect(Control view, Action<IReadOnlyList<Control>> inspect)
    {
        var window = new Window { Width = 900, Height = 700, Content = view };
        window.Show();

        try
        {
            var controls = view.GetVisualDescendants().OfType<Control>().ToArray();
            inspect(controls);
        }
        finally
        {
            window.Close();
        }
    }
}
