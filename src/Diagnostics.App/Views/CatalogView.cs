// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Core.Results;
using Core.UI.Adwaita;
using Diagnostics.Core.Presentation;

namespace Diagnostics.App.Views;

internal sealed class CatalogView : UserControl, ICatalogView
{
    private readonly StackPanel _modules = new() { Spacing = 12 };
    private readonly Dictionary<string, bool> _expanded = new(StringComparer.Ordinal);
    private readonly TextBlock _error = new() { Classes = { "error" }, IsVisible = false };

    public CatalogView()
    {
        var title = new TextBlock { Text = "Modules", Classes = { "title" } };
        ThemeResources.Bind(title, TextBlock.FontSizeProperty, "FontSizeTitle");
        var heading = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                title,
                new TextBlock
                {
                    Text = "Registered modules and their read-only checks",
                    Classes = { "muted" },
                },
            },
        };
        var panel = new StackPanel
        {
            Spacing = 12,
            Margin = new Thickness(20),
            MaxWidth = 860,
            Children =
            {
                heading,
                _error,
                _modules,
            },
        };
        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = panel,
        };
    }

    public event Action<string>? ModuleSelected;

    public void ShowCatalog(CatalogSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _modules.Children.Clear();

        if (snapshot.Modules.Count == 0)
        {
            _modules.Children.Add(new TextBlock { Text = "No registered module.", Classes = { "muted" } });
            return;
        }

        foreach (var module in snapshot.Modules)
        {
            var selected = string.Equals(module.Id, snapshot.SelectedModuleId, StringComparison.Ordinal);

            if (!_expanded.TryGetValue(module.Id, out var expanded))
            {
                expanded = selected;
                _expanded[module.Id] = expanded;
            }

            _modules.Children.Add(BuildModuleSection(module, selected, expanded));
        }
    }

    public void SetBusy(bool busy) => IsEnabled = !busy;

    public void ShowError(CoreError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        _error.Text = error.Message;
        _error.IsVisible = true;
    }

    private Expander BuildModuleSection(ModuleCatalogItem module, bool selected, bool expanded)
    {
        var expander = new Expander
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsExpanded = expanded,
            Header = BuildModuleHeader(module, selected),
            Content = new StackPanel
            {
                Spacing = 10,
                Margin = new Thickness(12, 0, 12, 12),
                Children =
                {
                    new TextBlock
                    {
                        Text = module.Description,
                        Classes = { "muted" },
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    },
                    BuildProbeList(module),
                    BuildPermissions(module),
                },
            },
        };
        expander.PropertyChanged += (_, change) =>
        {
            if (change.Property == Expander.IsExpandedProperty)
            {
                _expanded[module.Id] = expander.IsExpanded;
            }
        };
        return expander;
    }

    private Grid BuildModuleHeader(ModuleCatalogItem module, bool selected)
    {
        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 12,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var probeCount = module.Probes.Count == 1
            ? "1 probe"
            : $"{module.Probes.Count.ToString(CultureInfo.InvariantCulture)} probes";
        var titleStack = new StackPanel
        {
            Spacing = 1,
            Children =
            {
                new TextBlock { Text = module.DisplayName, Classes = { "heading" } },
                new TextBlock
                {
                    Text = $"{module.Id} · v{module.Version} · {probeCount}",
                    Classes = { "muted" },
                },
            },
        };
        var select = new Button
        {
            Content = selected ? "Selected" : "Select",
            IsEnabled = !selected,
            Classes = { "flat" },
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(select, $"Select module {module.DisplayName}");
        select.Click += (_, _) =>
        {
            _expanded[module.Id] = true;
            ModuleSelected?.Invoke(module.Id);
        };
        Grid.SetColumn(titleStack, 0);
        Grid.SetColumn(select, 1);
        header.Children.Add(titleStack);
        header.Children.Add(select);
        return header;
    }

    private static Border BuildPermissions(ModuleCatalogItem module)
    {
        var header = new TextBlock
        {
            Text = "Permissions and sensitive data",
            Margin = new Thickness(5, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        return ViewTheme.Frame(new Expander
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Header = header,
            IsExpanded = false,
            Content = new StackPanel
            {
                Spacing = 4,
                Margin = new Thickness(0, 0, 12, 12),
                Children =
                {
                    new TextBlock
                    {
                        Text = $"Permissions: {(module.Permissions.Count == 0 ? "none" : string.Join(", ", module.Permissions))}",
                        Classes = { "muted" },
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    },
                    new TextBlock
                    {
                        Text = $"Sensitive data: {(module.SensitiveData.Count == 0 ? "none" : string.Join(", ", module.SensitiveData))}",
                        Classes = { "muted" },
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    },
                    new TextBlock
                    {
                        Text = $"Module dependencies: {(module.Dependencies.Count == 0 ? "none" : string.Join(", ", module.Dependencies))}",
                        Classes = { "muted" },
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    },
                },
            },
        });
    }

    private static Border BuildProbeList(ModuleCatalogItem module)
    {
        var rows = new StackPanel();

        for (var index = 0; index < module.Probes.Count; index++)
        {
            if (index > 0)
            {
                var separator = new Border { Height = 1 };
                ThemeResources.Bind(separator, Border.BackgroundProperty, "RuleBrush");
                rows.Children.Add(separator);
            }

            rows.Children.Add(BuildProbeRow(module.Probes[index]));
        }

        var frame = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = ThemeResources.ResolveCornerRadius("SurfaceCornerRadius"),
            Child = rows,
        };
        ThemeResources.Bind(frame, Border.BackgroundProperty, "SurfaceBrush");
        ThemeResources.Bind(frame, Border.BorderBrushProperty, "RuleBrush");
        return frame;
    }

    private static Border BuildProbeRow(ProbeCatalogItem probe)
    {
        var timeout = new Border
        {
            Padding = new Thickness(8, 3),
            BorderThickness = new Thickness(1),
            CornerRadius = ThemeResources.ResolveCornerRadius("SurfaceCornerRadius"),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock
            {
                Text = $"Timeout: {FormatTimeout(probe.Timeout)}",
                Classes = { "muted" },
            },
        };
        ThemeResources.Bind(timeout, Border.BackgroundProperty, "SurfaceRaisedBrush");
        ThemeResources.Bind(timeout, Border.BorderBrushProperty, "RuleBrush");

        var meta = string.Join(
            " · ",
            probe.Id,
            $"v{probe.Version}",
            probe.Essential ? "essential" : "optional",
            probe.Dependencies.Count == 0
                ? "No dependency"
                : $"Depends on: {string.Join(", ", probe.Dependencies)}");
        var text = new StackPanel
        {
            Spacing = 3,
            Children =
            {
                new TextBlock { Text = probe.Title, FontWeight = Avalonia.Media.FontWeight.SemiBold },
                new TextBlock
                {
                    Text = probe.Description,
                    Classes = { "muted" },
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                },
                new TextBlock
                {
                    Text = meta,
                    Classes = { "muted" },
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                },
            },
        };
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 12,
            Margin = new Thickness(12, 10),
        };
        Grid.SetColumn(text, 0);
        Grid.SetColumn(timeout, 1);
        row.Children.Add(text);
        row.Children.Add(timeout);

        return new Border { Child = row };
    }

    private static string FormatTimeout(TimeSpan timeout) =>
        $"{timeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)} s";
}
