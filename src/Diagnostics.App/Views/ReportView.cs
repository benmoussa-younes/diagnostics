// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Core.Results;
using Core.UI.Adwaita;
using Diagnostics.Core.Presentation;

namespace Diagnostics.App.Views;

internal sealed class ReportView : UserControl, IReportView
{
    private readonly TextBlock _meta = new() { Classes = { "muted" }, IsVisible = false, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _status = new() { Classes = { "muted" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock _error = new() { Classes = { "error" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
    private readonly WrapPanel _redactionChips = new() { Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 8 };
    private readonly TextBlock _redactionEmpty = new() { Text = "Default masking applies on export.", Classes = { "muted" } };
    private readonly TextBox _json = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        MinHeight = 360,
        PlaceholderText = "No local report available.",
    };
    private readonly Button _export = new()
    {
        Content = "Export masked report",
        Classes = { "primary" },
        IsEnabled = false,
    };
    private bool _busy;
    private bool _hasReport;

    public ReportView()
    {
        AutomationProperties.SetName(_export, "Export masked report");
        AutomationProperties.SetName(_json, "Local JSON report preview");
        ThemeResources.Bind(_json, TextBox.FontFamilyProperty, "MonospaceFont");
        _export.Click += (_, _) => ExportRequested?.Invoke();

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var title = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = "Report", Classes = { "title" } },
                new TextBlock { Text = "Local preview · masked on export", Classes = { "muted" } },
            },
        };
        Grid.SetColumn(title, 0);
        Grid.SetColumn(_export, 1);
        header.Children.Add(title);
        header.Children.Add(_export);

        var redaction = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = "Hidden on export", Classes = { "muted" } },
                _redactionChips,
                _redactionEmpty,
            },
        };
        var page = new StackPanel
        {
            Spacing = 12,
            Margin = new Thickness(20),
            MaxWidth = 860,
            Children =
            {
                header,
                Rule(),
                _meta,
                _status,
                _error,
                redaction,
                Rule(),
                _json,
            },
        };
        Content = new ScrollViewer { Content = page };
    }

    public event Action? ExportRequested;

    public void ShowReport(ReportSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _hasReport = snapshot.HasReport;
        _json.Text = snapshot.LocalJson;
        _export.IsEnabled = snapshot.HasReport && !_busy;
        _meta.Text = snapshot.HasReport
            ? $"Run {snapshot.RunId ?? "local"} · {snapshot.ModuleTitle} · {snapshot.TimestampUtc}"
            : string.Empty;
        _meta.IsVisible = snapshot.HasReport;
        _status.Text = snapshot.ExportStatus ?? string.Empty;
        _status.IsVisible = !string.IsNullOrWhiteSpace(snapshot.ExportStatus);
        _error.IsVisible = false;
        _redactionChips.Children.Clear();

        foreach (var label in snapshot.RedactedLabels)
        {
            var chip = new Border
            {
                Padding = new Thickness(8, 3),
                CornerRadius = new CornerRadius(9999),
                BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = label, Classes = { "muted" } },
            };
            ThemeResources.Bind(chip, Border.BorderBrushProperty, "RuleBrush");
            _redactionChips.Children.Add(chip);
        }

        var hasChips = snapshot.HasReport && snapshot.RedactedLabels.Count > 0;
        _redactionChips.IsVisible = hasChips;
        _redactionEmpty.IsVisible = !hasChips;
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        if (busy)
        {
            _export.IsEnabled = false;
        }
        else if (_hasReport)
        {
            _export.IsEnabled = true;
        }
    }

    public void ShowError(CoreError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        _error.Text = error.Message;
        _error.IsVisible = true;
    }

    private static Border Rule() => ViewTheme.Rule();
}
