// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Core.Mvp.Services;
using Core.Results;
using Core.UI.Controls;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Presentation;

namespace Diagnostics.App.Views;

internal sealed class DetailView : UserControl, IDetailView
{
    private readonly StackPanel _content = new() { Spacing = 8 };
    private readonly TextBlock _error = new() { Classes = { "error" }, IsVisible = false };

    public DetailView()
    {
        _content.HorizontalAlignment = HorizontalAlignment.Stretch;
        var heading = new TextBlock
        {
            Text = "Details",
            Classes = { "heading" },
            Margin = new Thickness(16, 12, 16, 4),
        };
        var body = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(16, 4, 16, 16),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Children = { _content, _error },
        };
        var scroller = new ScrollViewer
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = body,
        };
        Grid.SetRow(scroller, 1);
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(heading, 0);
        root.Children.Add(heading);
        root.Children.Add(scroller);
        Content = root;
    }

    public void ShowDetail(DetailSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _content.Children.Clear();
        _error.IsVisible = false;

        if (snapshot.PlaceholderMessage is { Length: > 0 } placeholder && string.IsNullOrEmpty(snapshot.Target))
        {
            _content.Children.Add(new TextBlock
            {
                Text = placeholder,
                Classes = { "muted" },
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                Margin = new Thickness(4, 12, 4, 0),
            });
            return;
        }

        var status = new StatusChip();
        if (snapshot.StatusValue is { Length: > 0 })
        {
            status.Show(snapshot.StatusLabel, Severity(snapshot.StatusValue));
        }
        else
        {
            status.Show(snapshot.StatusLabel, MessageSeverity.Information);
        }

        AutomationProperties.SetName(status, $"Status: {snapshot.StatusLabel}");
        var header = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = snapshot.Title, Classes = { "heading" } },
                status,
            },
        };
        _content.Children.Add(header);

        if (snapshot.PlaceholderMessage is { Length: > 0 } message)
        {
            _content.Children.Add(new TextBlock
            {
                Text = message,
                Classes = { "muted" },
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            });
        }

        _content.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(snapshot.MeasurementSummary) ? "No measurement." : snapshot.MeasurementSummary,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Margin = new Thickness(0, 4, 0, 0),
        });

        foreach (var metric in snapshot.Metrics)
        {
            _content.Children.Add(ValueRow(metric.Name, metric.IsSensitive ? $"{metric.Value} (sensitive)" : metric.Value));
        }

        _content.Children.Add(ValueRow("Target", snapshot.Target));
        _content.Children.Add(ValueRow("Duration", $"{snapshot.DurationMilliseconds.ToString(CultureInfo.InvariantCulture)} ms"));

        if (!string.IsNullOrWhiteSpace(snapshot.Interpretation))
        {
            _content.Children.Add(ExpanderRow("Interpretation", new TextBlock
            {
                Text = snapshot.Interpretation,
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            }));
        }

        if (snapshot.Evidence.Count > 0)
        {
            var evidence = new StackPanel { Spacing = 4 };

            foreach (var item in snapshot.Evidence)
            {
                evidence.Children.Add(ValueRow(item.Label, item.IsSensitive ? $"{item.Value} (sensitive)" : item.Value));
            }

            _content.Children.Add(ExpanderRow($"Evidence ({snapshot.Evidence.Count})", evidence));
        }

        if (snapshot.Limits.Count > 0)
        {
            var limits = new StackPanel { Spacing = 4 };

            foreach (var limit in snapshot.Limits)
            {
                limits.Children.Add(new TextBlock
                {
                    Text = $"— {limit}",
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    Classes = { "muted" },
                });
            }

            _content.Children.Add(ExpanderRow($"Limits ({snapshot.Limits.Count})", limits));
        }

        if (snapshot.ErrorCode is { Length: > 0 } code)
        {
            _content.Children.Add(ExpanderRow("Error code", new TextBlock { Text = code, Classes = { "muted" } }));
        }
    }

    public void SetBusy(bool busy) => _content.IsEnabled = !busy;

    public void ShowError(CoreError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        _error.Text = error.Message;
        _error.IsVisible = true;
    }

    private static Grid ValueRow(string label, string value)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*"), HorizontalAlignment = HorizontalAlignment.Stretch };
        var name = new TextBlock
        {
            Text = label,
            Classes = { "muted" },
            Margin = new Thickness(0, 0, 8, 0),
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        };
        var content = new TextBlock
        {
            Text = value,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        };
        Grid.SetColumn(name, 0);
        Grid.SetColumn(content, 1);
        grid.Children.Add(name);
        grid.Children.Add(content);
        return grid;
    }

    private static Border ExpanderRow(string header, Control content) =>
        ViewTheme.Frame(new Expander
        {
            Header = header,
            IsExpanded = false,
            Content = content,
        });

    private static MessageSeverity Severity(string statusValue) =>
        statusValue switch
        {
            DiagnosticStatusExtensions.SuccessValue => MessageSeverity.Success,
            DiagnosticStatusExtensions.FailureValue => MessageSeverity.Error,
            DiagnosticStatusExtensions.WarningValue => MessageSeverity.Warning,
            _ => MessageSeverity.Information,
        };
}
