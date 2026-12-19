// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Core.Results;
using Diagnostics.Core.Presentation;

namespace Diagnostics.App.Views;

internal sealed class HistoryView : UserControl, IHistoryView
{
    private readonly StackPanel _groups = new() { Spacing = 8 };
    private readonly Button _clear = new()
    {
        Content = "Clear",
        Classes = { "flat" },
        IsEnabled = false,
    };
    private readonly TextBlock _status = new()
    {
        Classes = { "muted" },
        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        IsVisible = false,
    };

    public HistoryView()
    {
        AutomationProperties.SetName(_clear, "Clear run history");
        _clear.Click += (_, _) => ClearRequested?.Invoke();
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var title = new TextBlock { Text = "Runs", Classes = { "heading" } };
        Grid.SetColumn(title, 0);
        Grid.SetColumn(_clear, 1);
        header.Children.Add(title);
        header.Children.Add(_clear);

        Content = new StackPanel
        {
            Spacing = 8,
            Children = { header, _status, _groups },
        };
    }

    public event Action<string>? RunSelected;

    public event Action? ClearRequested;

    public void ShowHistory(HistorySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _clear.IsEnabled = snapshot.CanClear;
        _status.Text = snapshot.StatusMessage ?? string.Empty;
        _status.IsVisible = !string.IsNullOrWhiteSpace(snapshot.StatusMessage);
        _groups.Children.Clear();

        if (!snapshot.HasRuns)
        {
            _groups.Children.Add(new TextBlock
            {
                Text = "No runs yet",
                Classes = { "muted" },
            });
            return;
        }

        foreach (var group in snapshot.Groups)
        {
            _groups.Children.Add(new TextBlock
            {
                Text = group.Label,
                Classes = { "muted" },
            });

            foreach (var run in group.Runs)
            {
                var button = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(8, 6),
                    Classes = { "flat" },
                };

                if (run.IsSelected)
                {
                    global::Core.UI.Adwaita.ThemeResources.Bind(
                        button,
                        Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty,
                        "SelectedBrush");
                }

                AutomationProperties.SetName(button, $"{run.TimeLabel} {run.OutcomeLabel} {run.DurationLabel}");
                button.Click += (_, _) => RunSelected?.Invoke(run.RunId);
                button.Content = new StackPanel
                {
                    Spacing = 1,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = $"{run.TimeLabel} · {run.OutcomeLabel}",
                            FontWeight = Avalonia.Media.FontWeight.SemiBold,
                        },
                        new TextBlock
                        {
                            Text = run.DurationLabel,
                            Classes = { "muted" },
                        },
                    },
                };
                _groups.Children.Add(button);
            }
        }
    }

    public void SetBusy(bool busy) => IsEnabled = !busy;

    public void ShowError(CoreError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        _status.Text = error.Message;
        _status.IsVisible = true;
    }
}
