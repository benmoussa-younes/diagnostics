// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Core.Mvp.Views;
using Core.Results;
using Core.UI.Adwaita;

namespace Diagnostics.App.Views;

internal sealed record SidebarModule(string Id, string DisplayName, string Subtitle);

internal sealed class DiagnosticsShellView : UserControl, IView
{
    private readonly ContentControl _main = new();
    private readonly StackPanel _moduleButtons = new() { Spacing = 4 };
    private readonly Grid _modulePage;
    private readonly Border _inspectorDivider;
    private readonly Border _inspectorPanel;
    private readonly Control _catalogPage;
    private readonly Control _reportPage;
    private readonly Button _catalogButton;
    private readonly Button _reportButton;
    private Button? _activeButton;
    private Button? _firstModuleButton;

    public DiagnosticsShellView(
        CatalogView catalog,
        SummaryView summary,
        DetailView detail,
        ReportView report,
        HistoryView history)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(detail);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(history);

        _modulePage = new Grid { ColumnDefinitions = new ColumnDefinitions("*,1,380") };
        Grid.SetColumn(summary, 0);
        _inspectorDivider = Rule();
        Grid.SetColumn(_inspectorDivider, 1);
        _inspectorPanel = new Border
        {
            BorderThickness = new Thickness(0),
            Child = detail,
        };
        ThemeResources.Bind(_inspectorPanel, Border.BackgroundProperty, "SurfaceBrush");
        Grid.SetColumn(_inspectorPanel, 2);
        _modulePage.Children.Add(summary);
        _modulePage.Children.Add(_inspectorDivider);
        _modulePage.Children.Add(_inspectorPanel);
        SetInspectorVisible(false);
        _catalogPage = catalog;
        _reportPage = report;

        _catalogButton = SidebarButton("Module catalog", "Open module catalog", ShowCatalogPage);
        _reportButton = SidebarButton("Report", "Open local report", ShowReportPage);
        var sidebar = BuildSidebar(history);

        var sidebarPanel = new Border
        {
            Padding = new Thickness(12),
            Child = new ScrollViewer { Content = sidebar },
        };
        ThemeResources.Bind(sidebarPanel, Border.BackgroundProperty, "SurfaceBrush");
        var sidebarDivider = Rule();

        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("224,1,*") };
        Grid.SetColumn(sidebarPanel, 0);
        Grid.SetColumn(sidebarDivider, 1);
        Grid.SetColumn(_main, 2);
        layout.Children.Add(sidebarPanel);
        layout.Children.Add(sidebarDivider);
        layout.Children.Add(_main);
        _main.Content = _modulePage;
        AutomationProperties.SetName(layout, "Diagnostics workspace");
        Content = layout;
    }

    public event Action<string>? ModuleRequested;

    public void SetModules(IReadOnlyList<SidebarModule> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);

        _moduleButtons.Children.Clear();
        _firstModuleButton = null;

        foreach (var module in modules)
        {
            var id = module.Id;
            var button = new Button
            {
                Content = new StackPanel
                {
                    Spacing = 1,
                    Children =
                    {
                        new TextBlock { Text = module.DisplayName, FontWeight = Avalonia.Media.FontWeight.SemiBold },
                        new TextBlock { Text = module.Subtitle, Classes = { "muted" } },
                    },
                },
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left,
                Padding = new Thickness(10, 8),
                Classes = { "flat" },
            };
            AutomationProperties.SetName(button, $"Open {module.DisplayName} module");
            button.Click += (_, _) =>
            {
                _firstModuleButton = button;
                ModuleRequested?.Invoke(id);
                ShowModulePage();
            };
            _moduleButtons.Children.Add(button);
            _firstModuleButton ??= button;
        }

        if (_firstModuleButton is not null)
        {
            Activate(_firstModuleButton);
        }
    }

    public void ShowModulePage()
    {
        _main.Content = _modulePage;
        Activate(_firstModuleButton);
    }

    public void ShowCatalogPage()
    {
        _main.Content = _catalogPage;
        Activate(_catalogButton);
    }

    public void ShowReportPage()
    {
        _main.Content = _reportPage;
        Activate(_reportButton);
    }

    public void SetInspectorVisible(bool visible)
    {
        _inspectorDivider.IsVisible = visible;
        _inspectorPanel.IsVisible = visible;
        _modulePage.ColumnDefinitions[1].Width = visible ? new GridLength(1) : new GridLength(0);
        _modulePage.ColumnDefinitions[2].Width = visible ? new GridLength(380) : new GridLength(0);
    }

    public void SetBusy(bool busy)
    {
    }

    public void ShowError(CoreError error)
    {
    }

    private static Border Rule()
    {
        var border = new Border
        {
            Width = double.NaN,
            Height = 1,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        };
        ThemeResources.Bind(border, Border.BackgroundProperty, "RuleBrush");
        return border;
    }

    private static Button SidebarButton(string content, string automationName, Action onClick)
    {
        var button = new Button
        {
            Content = content,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            Classes = { "flat" },
        };
        AutomationProperties.SetName(button, automationName);
        button.Click += (_, _) => onClick();
        return button;
    }

    private void Activate(Button? button)
    {
        if (ReferenceEquals(_activeButton, button))
        {
            return;
        }

        if (_activeButton is not null)
        {
            _activeButton.ClearValue(TemplatedControl.BackgroundProperty);
        }

        _activeButton = button;

        if (_activeButton is not null)
        {
            ThemeResources.Bind(_activeButton, TemplatedControl.BackgroundProperty, "SelectedBrush");
        }
    }

    private StackPanel BuildSidebar(HistoryView history)
    {
        var separator = Rule();
        var separatorSecond = Rule();
        return new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Diagnostics", Classes = { "heading" }, Margin = new Thickness(4, 4, 0, 4) },
                separator,
                new TextBlock { Text = "Modules", Classes = { "muted" } },
                _moduleButtons,
                _catalogButton,
                separatorSecond,
                new TextBlock { Text = "Output", Classes = { "muted" } },
                _reportButton,
                new Border { Height = 1, Opacity = 0.6 },
                history,
            },
        };
    }
}
