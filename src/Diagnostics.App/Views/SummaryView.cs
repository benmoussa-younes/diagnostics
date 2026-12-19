// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Core.Mvp.Services;
using Core.Results;
using Core.UI.Adwaita;
using Core.UI.Controls;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Presentation;

namespace Diagnostics.App.Views;

internal sealed class SummaryView : UserControl, ISummaryView
{
    private readonly TextBox _dnsTarget = new() { PlaceholderText = "debian.org", MinWidth = 160 };
    private readonly TextBox _httpsTarget = new() { PlaceholderText = "https://www.debian.org/", MinWidth = 160 };
    private readonly StackPanel _editor;
    private readonly Button _editButton = new() { Content = "Edit targets", Classes = { "flat" } };
    private readonly Button _runButton = new() { Content = "Run check", Classes = { "primary" } };
    private readonly Button _cancelButton = new() { Content = "Stop", IsVisible = false };
    private readonly TextBlock _readOnlyCaption = new() { Text = "Read-only", Classes = { "muted" } };
    private readonly TextBlock _targetsSummary = new() { Classes = { "muted" }, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    private readonly TextBlock _historical = new() { Classes = { "muted" }, IsVisible = false };
    private readonly StatusChip _overallChip = new();
    private readonly TextBlock _headline = new() { Classes = { "heading" } };
    private readonly TextBlock _detail = new() { Classes = { "muted" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _counts = new() { Classes = { "muted" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _status = new() { Classes = { "muted" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock _error = new() { Classes = { "error" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock _probeCount = new() { Classes = { "muted" } };
    private readonly ListBox _probes;
    private readonly List<ProbeRow> _probeRows = [];
    private readonly StackPanel _resultPanel;
    private readonly EmptyState _empty = new();
    private bool _updatingProbes;

    public SummaryView()
    {
        AutomationProperties.SetName(_dnsTarget, "DNS name to resolve");
        AutomationProperties.SetName(_httpsTarget, "HTTPS URL to contact");
        AutomationProperties.SetName(_runButton, "Run check");
        AutomationProperties.SetName(_cancelButton, "Stop running check");
        AutomationProperties.SetName(_editButton, "Edit targets");

        _runButton.Click += (_, _) =>
            RunRequested?.Invoke(new DiagnosticTargets(_dnsTarget.Text ?? string.Empty, _httpsTarget.Text ?? string.Empty));
        _cancelButton.Click += (_, _) => CancelRequested?.Invoke();
        _editButton.Click += (_, _) => ToggleEditor();
        _empty.Configure("Run a read-only network check", "Link · DNS · HTTPS", string.Empty);
        _empty.MinHeight = 360;

        var done = new Button
        {
            Content = "Done",
            Classes = { "flat" },
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        done.Click += (_, _) => ToggleEditor();
        _editor = new StackPanel
        {
            Spacing = 8,
            IsVisible = false,
            Children =
            {
                new FieldRow("DNS name", _dnsTarget, 120),
                new FieldRow("HTTPS URL", _httpsTarget, 120),
                done,
            },
        };

        var title = new TextBlock { Text = "Network", Classes = { "title" } };
        ThemeResources.Bind(title, TextBlock.FontSizeProperty, "FontSizeTitle");
        var titleStack = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                title,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children = { _readOnlyCaption, _historical },
                },
            },
        };
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _cancelButton, _runButton },
        };
        var titleRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(titleStack, 0);
        Grid.SetColumn(actions, 1);
        titleRow.Children.Add(titleStack);
        titleRow.Children.Add(actions);

        var targetsLabel = new TextBlock { Text = "Targets", FontWeight = Avalonia.Media.FontWeight.SemiBold };
        var targetsValues = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { targetsLabel, _targetsSummary },
        };
        var targetsRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(targetsValues, 0);
        Grid.SetColumn(_editButton, 1);
        targetsRow.Children.Add(targetsValues);
        targetsRow.Children.Add(_editButton);

        var targetBox = new Border
        {
            Padding = new Thickness(12, 10),
            CornerRadius = ThemeResources.ResolveCornerRadius("SurfaceCornerRadius"),
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Spacing = 10,
                Children = { targetsRow, _editor },
            },
        };
        ThemeResources.Bind(targetBox, Border.BackgroundProperty, "SurfaceRaisedBrush");
        ThemeResources.Bind(targetBox, Border.BorderBrushProperty, "RuleBrush");
        var targetsSection = new StackPanel
        {
            Margin = new Thickness(0, 0, 0, 8),
            Children = { targetBox },
        };

        _overallChip.VerticalAlignment = VerticalAlignment.Center;
        _headline.VerticalAlignment = VerticalAlignment.Center;
        var hero = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 12,
                    Children = { _overallChip, _headline },
                },
                _detail,
                _counts,
            },
        };

        _probes = new ListBox
        {
            SelectionMode = SelectionMode.Single,
        };
        AutomationProperties.SetName(_probes, "Probe results");
        _probes.SelectionChanged += OnProbeSelectionChanged;

        var probesHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 12, 0, 0) };
        var probesTitle = new TextBlock { Text = "Probes", Classes = { "heading" } };
        Grid.SetColumn(probesTitle, 0);
        Grid.SetColumn(_probeCount, 1);
        probesHeader.Children.Add(probesTitle);
        probesHeader.Children.Add(_probeCount);

        _resultPanel = new StackPanel
        {
            Spacing = 14,
            Margin = new Thickness(0, 16, 0, 0),
            Children =
            {
                new Card { Child = hero, Margin = new Thickness(0) },
                new StackPanel
                {
                    Spacing = 6,
                    Children = { probesHeader, _probes },
                },
            },
        };

        var page = new StackPanel
        {
            Spacing = 0,
            Margin = new Thickness(20),
            Children =
            {
                titleRow,
                Rule(),
                targetsSection,
                _status,
                _error,
                _empty,
                _resultPanel,
            },
        };
        Content = new ScrollViewer { Content = page };
    }

    public event Action<DiagnosticTargets>? RunRequested;

    public event Action? CancelRequested;

    public event Action<string>? ProbeSelected;

    public void ShowSummary(SummarySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _runButton.Content = snapshot.IsHistorical ? "New run" : "Run check";
        AutomationProperties.SetName(_runButton, snapshot.IsHistorical ? "Start a new run" : "Run check");
        _runButton.IsEnabled = snapshot.CanRun;
        _cancelButton.IsVisible = snapshot.IsRunning;
        _cancelButton.IsEnabled = snapshot.CanCancel;
        _readOnlyCaption.Text = $"Read-only · {snapshot.Probes.Count.ToString(CultureInfo.InvariantCulture)} checks";
        _historical.Text = snapshot.IsHistorical
            ? $"· Past run · {ShortTime(snapshot.RunTimestampUtc)}"
            : string.Empty;
        _historical.IsVisible = snapshot.IsHistorical;
        _targetsSummary.Text = $"{snapshot.Targets.DnsHost} · {snapshot.Targets.HttpsUrl}";

        if (!string.IsNullOrWhiteSpace(snapshot.ValidationError))
        {
            _editor.IsVisible = true;
        }

        _headline.Text = snapshot.Summary.Headline;
        _detail.Text = snapshot.Summary.Detail;
        _detail.IsVisible = !string.IsNullOrWhiteSpace(snapshot.Summary.Detail) &&
            (snapshot.IsRunning || snapshot.Summary.Outcome is "failure" or "incomplete" or "warning");
        _overallChip.Show(OutcomeLabel(snapshot.Summary.Outcome), Severity(snapshot.Summary.Outcome));
        _counts.Text = BuildCounts(snapshot.Summary.Counts);
        _status.Text = snapshot.StatusMessage ?? string.Empty;
        _status.IsVisible = !string.IsNullOrWhiteSpace(snapshot.StatusMessage);
        _error.Text = snapshot.ValidationError ?? string.Empty;
        _error.IsVisible = !string.IsNullOrWhiteSpace(snapshot.ValidationError);

        var showResult = snapshot.HasResult || snapshot.IsRunning;
        _empty.IsVisible = !showResult;
        _resultPanel.IsVisible = showResult;
        _probeCount.Text = snapshot.Probes.Count.ToString(CultureInfo.InvariantCulture);

        _updatingProbes = true;
        try
        {
            var sameShape = _probeRows.Count == snapshot.Probes.Count;

            if (sameShape)
            {
                for (var index = 0; index < snapshot.Probes.Count; index++)
                {
                    if (!string.Equals(_probeRows[index].ProbeId, snapshot.Probes[index].ProbeId, StringComparison.Ordinal))
                    {
                        sameShape = false;
                        break;
                    }
                }
            }

            if (!sameShape)
            {
                _probes.Items.Clear();
                _probeRows.Clear();

                foreach (var probe in snapshot.Probes)
                {
                    _probeRows.Add(CreateProbeRow(probe));
                    _probes.Items.Add(_probeRows[^1].Item);
                }
            }

            var selectedIndex = -1;

            for (var index = 0; index < snapshot.Probes.Count; index++)
            {
                var probe = snapshot.Probes[index];
                var row = _probeRows[index];
                row.Chip.Show(probe.StatusLabel, ProbeSeverity(probe.StatusValue));
                row.Title.Text = probe.Title;
                row.Summary.Text = probe.Summary;
                row.Duration.Text = $"{probe.DurationMilliseconds.ToString(CultureInfo.InvariantCulture)} ms";
                row.Item.Tag = probe.ProbeId;
                AutomationProperties.SetName(row.Item, $"{probe.Title}: {probe.StatusLabel}");

                if (probe.IsSelected)
                {
                    selectedIndex = index;
                }
            }

            _probes.SelectedIndex = selectedIndex;
        }
        finally
        {
            _updatingProbes = false;
        }
    }

    public void ShowTargets(DiagnosticTargets targets)
    {
        ArgumentNullException.ThrowIfNull(targets);

        if (!string.Equals(_dnsTarget.Text, targets.DnsHost, StringComparison.Ordinal))
        {
            _dnsTarget.Text = targets.DnsHost;
        }

        if (!string.Equals(_httpsTarget.Text, targets.HttpsUrl, StringComparison.Ordinal))
        {
            _httpsTarget.Text = targets.HttpsUrl;
        }
    }

    public void SetBusy(bool busy)
    {
        _dnsTarget.IsEnabled = !busy;
        _httpsTarget.IsEnabled = !busy;
    }

    public void ShowError(CoreError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        _error.Text = error.Message;
        _error.IsVisible = true;
    }

    private static ProbeRow CreateProbeRow(ProbeSummaryItem probe)
    {
        var chip = new StatusChip { VerticalAlignment = VerticalAlignment.Center };
        chip.Show(probe.StatusLabel, ProbeSeverity(probe.StatusValue));
        var title = new TextBlock { Text = probe.Title, FontWeight = Avalonia.Media.FontWeight.SemiBold };
        var summary = new TextBlock
        {
            Text = probe.Summary,
            Classes = { "muted" },
            TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
        };
        var titleStack = new StackPanel
        {
            Spacing = 1,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { title, summary },
        };
        var duration = new TextBlock
        {
            Text = $"{probe.DurationMilliseconds.ToString(CultureInfo.InvariantCulture)} ms",
            Classes = { "muted" },
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
        };
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 12,
        };
        Grid.SetColumn(chip, 0);
        Grid.SetColumn(titleStack, 1);
        Grid.SetColumn(duration, 2);
        grid.Children.Add(chip);
        grid.Children.Add(titleStack);
        grid.Children.Add(duration);
        var item = new ListBoxItem
        {
            Content = grid,
            Tag = probe.ProbeId,
            Padding = new Thickness(12, 9),
        };
        AutomationProperties.SetName(item, $"{probe.Title}: {probe.StatusLabel}");
        return new ProbeRow(probe.ProbeId, item, chip, title, summary, duration);
    }

    private void OnProbeSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_updatingProbes)
        {
            return;
        }

        if (_probes.SelectedItem is ListBoxItem { Tag: string probeId })
        {
            ProbeSelected?.Invoke(probeId);
        }
    }

    private void ToggleEditor() => _editor.IsVisible = !_editor.IsVisible;

    private static Border Rule() => ViewTheme.Rule(16);

    private static string BuildCounts(DiagnosticStatusCounts counts) =>
        string.Concat(
            counts.Success.ToString(CultureInfo.InvariantCulture), " success · ",
            counts.Failure.ToString(CultureInfo.InvariantCulture), " failure · ",
            counts.Warning.ToString(CultureInfo.InvariantCulture), " warning · ",
            counts.Indeterminate.ToString(CultureInfo.InvariantCulture), " indeterminate · ",
            counts.NotTested.ToString(CultureInfo.InvariantCulture), " not tested");

    private static string ShortTime(string? timestampUtc) =>
        DateTimeOffset.TryParse(
            timestampUtc,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var parsed)
                ? parsed.ToUniversalTime().ToString("HH:mm 'UTC'", CultureInfo.InvariantCulture)
                : string.Empty;

    private static string OutcomeLabel(string outcome) =>
        outcome switch
        {
            "success" => "Success",
            "failure" => "Failure",
            "warning" => "Warning",
            _ => "Incomplete",
        };

    private static MessageSeverity Severity(string outcome) =>
        outcome switch
        {
            "success" => MessageSeverity.Success,
            "failure" => MessageSeverity.Error,
            "warning" => MessageSeverity.Warning,
            _ => MessageSeverity.Information,
        };

    private static MessageSeverity ProbeSeverity(string? statusValue) =>
        statusValue switch
        {
            DiagnosticStatusExtensions.SuccessValue => MessageSeverity.Success,
            DiagnosticStatusExtensions.FailureValue => MessageSeverity.Error,
            DiagnosticStatusExtensions.WarningValue => MessageSeverity.Warning,
            _ => MessageSeverity.Information,
        };

    private sealed record ProbeRow(
        string ProbeId,
        ListBoxItem Item,
        StatusChip Chip,
        TextBlock Title,
        TextBlock Summary,
        TextBlock Duration);
}
