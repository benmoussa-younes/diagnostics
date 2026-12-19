// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Diagnostics.App.Views;
using Diagnostics.Core.Contracts;
using Diagnostics.Core.Presentation;
using Diagnostics.IntegrationTests.Support;

namespace Diagnostics.IntegrationTests;

public sealed class ViewBehaviorTests
{
    [Fact]
    public async Task The_summary_view_is_passive_and_forwards_actions_from_its_snapshot()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new SummaryView();
            var window = Show(view);
            try
            {
                DiagnosticTargets? requested = null;
                string? selectedProbe = null;
                var cancelled = false;
                view.RunRequested += targets => requested = targets;
                view.ProbeSelected += probeId => selectedProbe = probeId;
                view.CancelRequested += () => cancelled = true;
                view.ShowTargets(new DiagnosticTargets("localhost", "https://localhost/"));

                view.ShowSummary(Snapshot(hasResult: false, isRunning: false, isHistorical: false));
                window.UpdateLayout();
                var emptyText = view.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToArray();
                Assert.Contains("Run a read-only network check", emptyText);

                view.ShowSummary(Snapshot(hasResult: true, isRunning: false, isHistorical: true));
                window.UpdateLayout();
                Assert.Equal(3, view.GetVisualDescendants().OfType<ListBox>().Single().ItemCount);
                var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToArray();
                Assert.Contains(
                    view.GetVisualDescendants().OfType<Border>(),
                    border => Math.Abs(border.Height - 1) < 0.01 && border.Margin.Top >= 16);
                Assert.Contains("Executed probes succeeded", texts);
                Assert.Contains(texts, text => text?.Contains("Past run", StringComparison.Ordinal) == true);
                Assert.Contains(texts, text => text?.Contains("3 success", StringComparison.Ordinal) == true);

                var buttons = view.GetVisualDescendants().OfType<Button>().ToArray();
                var run = buttons.Single(button => Equals(button.Content, "New run"));
                Assert.True(run.Focusable);
                run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal("localhost", requested?.DnsHost);
                Assert.Equal("https://localhost/", requested?.HttpsUrl);

                var probes = view.GetVisualDescendants().OfType<ListBox>().Single();
                Assert.Equal(3, probes.ItemCount);
                var firstRow = Assert.IsType<ListBoxItem>(probes.Items[0]);
                var rowGrid = Assert.IsType<Grid>(firstRow.Content);
                Assert.True(rowGrid.ColumnSpacing >= 12);
                Assert.Equal(Avalonia.Layout.VerticalAlignment.Center, ((Control)rowGrid.Children[0]).VerticalAlignment);
                Assert.Equal(Avalonia.Layout.VerticalAlignment.Center, ((Control)rowGrid.Children[1]).VerticalAlignment);
                probes.SelectedIndex = 1;
                Assert.Equal("network.dns", selectedProbe);

                view.ShowSummary(Snapshot(hasResult: true, isRunning: false, isHistorical: true, selectedProbeId: "network.dns"));
                window.UpdateLayout();
                Assert.Equal(3, probes.ItemCount);
                Assert.Equal(1, probes.SelectedIndex);
                Assert.True(probes.IsVisible);
                Assert.All(probes.Items.OfType<ListBoxItem>(), item => Assert.True(item.IsEffectivelyVisible));

                var edit = buttons.Single(button => Equals(button.Content, "Edit targets"));
                var dnsBox = view.GetVisualDescendants().OfType<TextBox>().Single(box => AutomationProperties.GetName(box) == "DNS name to resolve");
                Assert.False(dnsBox.IsEffectivelyVisible);
                edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                Assert.True(dnsBox.IsEffectivelyVisible);

                view.ShowSummary(Snapshot(hasResult: true, isRunning: true, isHistorical: false));
                window.UpdateLayout();
                var stop = view.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Stop"));
                Assert.True(stop.IsVisible);
                Assert.True(stop.IsEnabled);
                stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(cancelled);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_report_view_exposes_redaction_chips_and_forwards_export()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new ReportView();
            var window = Show(view);
            try
            {
                var exported = false;
                view.ExportRequested += () => exported = true;
                view.ShowReport(new ReportSnapshot(
                    true,
                    "{\"schemaVersion\":\"0.1.0\"}",
                    "network",
                    "2026-12-19T10:00:00.000Z",
                    "Export ready.",
                    "diagnostics-report-masked.json")
                {
                    RunId = "run-20261219-100000Z-test0001",
                    RedactedLabels = ["SSID", "MAC address", "Public IP", "Selected DNS servers"],
                });
                var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToArray();
                Assert.Contains("SSID", texts);
                Assert.Contains("MAC address", texts);
                Assert.Contains("Public IP", texts);
                Assert.Contains("Selected DNS servers", texts);
                Assert.Contains(texts, text => text?.Contains("run-20261219-100000Z-test0001", StringComparison.Ordinal) == true);
                Assert.Contains(texts, text => text == "Export ready.");

                var export = view.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Export masked report"));
                Assert.True(export.IsEnabled);
                export.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(exported);

                view.ShowReport(new ReportSnapshot(false, string.Empty, null, null, null, "x.json"));
                Assert.False(export.IsEnabled);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_history_view_renders_groups_and_forwards_selection_and_clear()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new HistoryView();
            var window = Show(view);
            try
            {
                string? selected = null;
                var cleared = false;
                view.RunSelected += runId => selected = runId;
                view.ClearRequested += () => cleared = true;

                view.ShowHistory(new HistorySnapshot(
                    [
                        new HistoryGroupSnapshot(
                            "Today",
                            [new HistoryRunItem("run-1", "10:22", "success", "Success", "42 ms", true)]),
                    ],
                    true,
                    true,
                    "run-1",
                    null));
                window.UpdateLayout();
                var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToArray();
                Assert.Contains("Today", texts);
                Assert.Contains(texts, text => text?.Contains("10:22", StringComparison.Ordinal) == true);
                var run = view.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetName(button) == "10:22 Success 42 ms");
                run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal("run-1", selected);
                var clear = view.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Clear"));
                Assert.True(clear.IsEnabled);
                clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(cleared);

                view.ShowHistory(new HistorySnapshot([], false, false, null, null));
                window.UpdateLayout();
                var emptyTexts = view.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToArray();
                Assert.Contains("No runs yet", emptyTexts);
                Assert.False(clear.IsEnabled);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_detail_view_keeps_evidence_and_limits_collapsed_until_requested()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new DetailView();
            var window = Show(view);
            try
            {
                view.ShowDetail(new DetailSnapshot(
                    "network.link",
                    "Network link",
                    string.Empty,
                    "success",
                    "Success",
                    "wlan0",
                    30,
                    "Link active on wlan0 (wifi).",
                    [new DetailMetric("Interface", "wlan0", false), new DetailMetric("SSID", "ExampleWifi", true)],
                    [new DetailEvidence("Tool", "NetworkManager (nmcli)", false)],
                    "Read-only link measurement.",
                    ["Single point-in-time read."],
                    [],
                    true,
                    null,
                    null));

                var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToArray();
                Assert.Contains("Link active on wlan0 (wifi).", texts);
                Assert.Contains("wlan0", texts);
                Assert.Contains("ExampleWifi (sensitive)", texts);
                var expanders = view.GetVisualDescendants().OfType<Expander>().ToArray();
                Assert.Equal(3, expanders.Length);
                Assert.All(expanders, expander =>
                {
                    Assert.False(expander.IsExpanded);
                    Assert.Equal(Avalonia.Layout.HorizontalAlignment.Stretch, expander.HorizontalAlignment);
                });
                var frames = view.GetVisualDescendants().OfType<Border>()
                    .Where(border => border.Child is Expander)
                    .ToArray();
                Assert.Equal(3, frames.Length);
                Assert.All(frames, frame =>
                {
                    Assert.NotNull(frame.Background);
                    Assert.NotNull(frame.BorderBrush);
                    Assert.True(frame.BorderThickness.Left >= 1);
                });

                view.ShowDetail(new DetailSnapshot(
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    null,
                    "Pending",
                    string.Empty,
                    0,
                    string.Empty,
                    [],
                    [],
                    string.Empty,
                    [],
                    [],
                    false,
                    null,
                    "Select a probe to see details."));
                Assert.Contains(
                    "Select a probe to see details.",
                    view.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text));
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_catalog_expander_header_is_aligned_with_the_module_content()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new CatalogView();
            var window = Show(view);
            try
            {
                view.ShowCatalog(new CatalogSnapshot(
                    [
                        new ModuleCatalogItem(
                            "network",
                            "0.1.0",
                            "Network",
                            "Network checks.",
                            [],
                            ["network.observe"],
                            ["SSID"],
                            [
                                new ProbeCatalogItem(
                                    "network.link",
                                    "0.1.0",
                                    "Network link",
                                    "Reads link state.",
                                    [],
                                    TimeSpan.FromSeconds(5),
                                    true),
                            ]),
                    ],
                    "network"));
                window.UpdateLayout();

                Assert.Contains(
                    "network · v0.1.0 · 1 probe",
                    view.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text));
                var expander = view.GetVisualDescendants().OfType<Expander>()
                    .Single(item => item.Header is TextBlock { Text: "Permissions and sensitive data" });
                var header = Assert.IsType<TextBlock>(expander.Header);
                Assert.Equal(Avalonia.Layout.VerticalAlignment.Center, header.VerticalAlignment);
                Assert.True(header.Margin.Left >= 0);
                Assert.Equal(Avalonia.Layout.HorizontalAlignment.Stretch, expander.HorizontalAlignment);
                var frame = Assert.Single(view.GetVisualDescendants().OfType<Border>(), border => border.Child == expander);
                Assert.NotNull(frame.Background);
                Assert.NotNull(frame.BorderBrush);
                Assert.True(frame.BorderThickness.Left >= 1);
                var toggle = expander.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single();
                var toggleOrigin = header.TranslatePoint(new Point(0, 0), toggle);
                Assert.NotNull(toggleOrigin);
                var headerCenter = toggleOrigin.Value.Y + (header.Bounds.Height / 2);
                Assert.InRange(Math.Abs(headerCenter - (toggle.Bounds.Height / 2)), 0, 2);
                var headerOrigin = header.TranslatePoint(new Point(0, 0), frame);
                Assert.NotNull(headerOrigin);
                Assert.True(headerOrigin.Value.X >= 8);
                expander.IsExpanded = true;
                window.UpdateLayout();
                var permission = view.GetVisualDescendants().OfType<TextBlock>()
                    .Single(text => text.Text?.StartsWith("Permissions:", StringComparison.Ordinal) == true);
                var contentOrigin = permission.TranslatePoint(new Point(0, 0), frame);
                Assert.NotNull(contentOrigin);
                Assert.InRange(contentOrigin.Value.X, headerOrigin.Value.X - 2, headerOrigin.Value.X + 2);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_catalog_view_labels_probe_timeouts_and_dependencies()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new CatalogView();
            var window = Show(view);
            try
            {
                view.ShowCatalog(new CatalogSnapshot(
                    [
                        new ModuleCatalogItem(
                            "network",
                            "0.1.0",
                            "Network",
                            "Network checks.",
                            [],
                            ["network.observe"],
                            ["SSID"],
                            [
                                new ProbeCatalogItem(
                                    "network.link",
                                    "0.1.0",
                                    "Network link",
                                    "Reads link state.",
                                    [],
                                    TimeSpan.FromSeconds(5),
                                    true),
                                new ProbeCatalogItem(
                                    "network.https",
                                    "0.1.0",
                                    "HTTPS contact",
                                    "Contacts a URL.",
                                    ["network.link"],
                                    TimeSpan.FromSeconds(8),
                                    true),
                                new ProbeCatalogItem(
                                    "network.extra",
                                    "0.1.0",
                                    "Extra check",
                                    "Optional probe.",
                                    [],
                                    TimeSpan.FromSeconds(6),
                                    false),
                            ]),
                    ],
                    "network"));
                window.UpdateLayout();

                var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToArray();
                Assert.Contains("Registered modules and their read-only checks", texts);
                Assert.Contains("network · v0.1.0 · 3 probes", texts);
                Assert.Contains("Timeout: 5 s", texts);
                Assert.Contains("Timeout: 8 s", texts);
                Assert.Contains("Timeout: 6 s", texts);
                Assert.Contains(texts, text => text?.Contains("essential", StringComparison.Ordinal) == true);
                Assert.Contains(texts, text => text?.Contains("optional", StringComparison.Ordinal) == true);
                Assert.Contains(texts, text => text?.Contains("No dependency", StringComparison.Ordinal) == true);
                Assert.Contains(texts, text => text?.Contains("Depends on: network.link", StringComparison.Ordinal) == true);
                Assert.Contains(view.GetVisualDescendants().OfType<Border>(), border =>
                    border.Child is TextBlock { Text: "Timeout: 5 s" } &&
                    border.Background is not null &&
                    border.BorderBrush is not null);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_catalog_modules_are_collapsible_preserve_state_and_scroll()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new CatalogView();
            var window = new Window { Width = 900, Height = 320, Content = view };
            window.Show();
            window.UpdateLayout();

            try
            {
                var modules = new List<ModuleCatalogItem>
                {
                    new(
                        "network",
                        "0.1.0",
                        "Network",
                        "Network checks.",
                        [],
                        ["network.observe"],
                        ["SSID"],
                        [
                            new ProbeCatalogItem(
                                "network.link",
                                "0.1.0",
                                "Network link",
                                "Reads link state.",
                                [],
                                TimeSpan.FromSeconds(5),
                                true),
                        ]),
                };

                for (var index = 1; index < 12; index++)
                {
                    modules.Add(new ModuleCatalogItem(
                        $"module{index}",
                        "0.1.0",
                        $"Module {index}",
                        "Description.",
                        [],
                        ["network.observe"],
                        [],
                        [
                            new ProbeCatalogItem(
                                $"module{index}.probe",
                                "0.1.0",
                                "Probe",
                                "Runs.",
                                [],
                                TimeSpan.FromSeconds(5),
                                true),
                        ]));
                }

                string? selectedModule = null;
                view.ModuleSelected += moduleId => selectedModule = moduleId;
                view.ShowCatalog(new CatalogSnapshot(modules, "network"));
                window.UpdateLayout();

                var moduleExpanders = view.GetVisualDescendants().OfType<Expander>()
                    .Where(expander => expander.Header is Grid)
                    .ToArray();
                Assert.Equal(12, moduleExpanders.Length);
                Assert.True(moduleExpanders[0].IsExpanded);
                Assert.All(moduleExpanders.Skip(1), expander => Assert.False(expander.IsExpanded));

                var networkSelect = moduleExpanders[0].GetVisualDescendants().OfType<Button>()
                    .Single(button => Equals(button.Content, "Selected"));
                Assert.Equal("Selected", networkSelect.Content);
                var selectOrigin = networkSelect.TranslatePoint(new Point(0, 0), moduleExpanders[0]);
                Assert.NotNull(selectOrigin);
                Assert.True(selectOrigin.Value.X + networkSelect.Bounds.Width <= moduleExpanders[0].Bounds.Width + 1);

                var select = view.GetVisualDescendants().OfType<Button>()
                    .First(button => Equals(button.Content, "Select"));
                select.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal("module1", selectedModule);

                moduleExpanders[0].IsExpanded = false;
                window.UpdateLayout();
                view.ShowCatalog(new CatalogSnapshot(modules, "module1"));
                window.UpdateLayout();
                moduleExpanders = view.GetVisualDescendants().OfType<Expander>()
                    .Where(expander => expander.Header is Grid)
                    .ToArray();
                Assert.False(moduleExpanders[0].IsExpanded);
                Assert.True(moduleExpanders[1].IsExpanded);

                var scroller = view.GetVisualDescendants().OfType<ScrollViewer>().Single();
                Assert.Equal(Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, scroller.VerticalScrollBarVisibility);
                Assert.True(scroller.Extent.Height > scroller.Viewport.Height);
                scroller.Offset = new Vector(0, scroller.Extent.Height - scroller.Viewport.Height);
                window.UpdateLayout();
                Assert.True(scroller.Offset.Y > 0);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_detail_inspector_scrolls_when_expanders_exceed_the_available_height()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var view = new DetailView();
            var window = new Window { Width = 1000, Height = 360, Content = view };
            window.Show();
            window.UpdateLayout();
            try
            {
                view.ShowDetail(new DetailSnapshot(
                    "network.link",
                    "Network link",
                    string.Empty,
                    "success",
                    "Success",
                    "wlan0",
                    30,
                    "Link active on wlan0 (wifi).",
                    [new DetailMetric("Interface", "wlan0", false)],
                    Enumerable.Range(0, 8).Select(index => new DetailEvidence($"Evidence {index}", $"Value {index}", false)).ToArray(),
                    new string('A', 260),
                    Enumerable.Range(0, 8).Select(index => $"Limit line {index} with enough text to wrap across the inspector width.").ToArray(),
                    [],
                    true,
                    null,
                    null));
                window.UpdateLayout();
                var expanders = view.GetVisualDescendants().OfType<Expander>().ToArray();
                Assert.Equal(3, expanders.Length);
                expanders[0].IsExpanded = true;
                expanders[1].IsExpanded = true;
                window.UpdateLayout();
                var scroller = view.GetVisualDescendants().OfType<ScrollViewer>().Single();
                Assert.True(scroller.Extent.Height > scroller.Viewport.Height);
                Assert.Equal(Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, scroller.VerticalScrollBarVisibility);
                var maxOffset = scroller.Extent.Height - scroller.Viewport.Height;
                scroller.Offset = new Vector(0, maxOffset);
                window.UpdateLayout();
                Assert.True(scroller.Offset.Y > 0);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task The_shell_view_switches_between_module_catalog_report_and_module_pages()
    {
        await HeadlessTestSession.RunAsync(() =>
        {
            var shell = new DiagnosticsShellView(
                new CatalogView(),
                new SummaryView(),
                new DetailView(),
                new ReportView(),
                new HistoryView());
            shell.SetModules([new SidebarModule("network", "Network", "3 checks · read-only")]);
            var window = Show(shell);
            try
            {
                var buttons = shell.GetVisualDescendants().OfType<Button>().ToArray();
                var summaryView = shell.GetVisualDescendants().OfType<SummaryView>().Single();
                var detailView = shell.GetVisualDescendants().OfType<DetailView>().Single();
                Assert.False(detailView.IsEffectivelyVisible);
                var collapsedWidth = summaryView.Bounds.Width;

                shell.SetInspectorVisible(true);
                window.UpdateLayout();
                Assert.True(detailView.IsEffectivelyVisible);
                var summaryOrigin = summaryView.TranslatePoint(new Avalonia.Point(0, 0), shell);
                var detailOrigin = detailView.TranslatePoint(new Avalonia.Point(0, 0), shell);
                Assert.NotNull(summaryOrigin);
                Assert.NotNull(detailOrigin);
                Assert.True(summaryView.Bounds.Width < collapsedWidth);
                Assert.True(
                    summaryOrigin.Value.X + summaryView.Bounds.Width <= detailOrigin.Value.X + 1,
                    $"Summary ({summaryOrigin.Value.X}+{summaryView.Bounds.Width}) overlaps detail ({detailOrigin.Value.X})");
                Assert.True(detailView.Bounds.Width >= 360);

                shell.SetInspectorVisible(false);
                window.UpdateLayout();
                Assert.False(detailView.IsEffectivelyVisible);
                Assert.Equal(collapsedWidth, summaryView.Bounds.Width);
                shell.SetInspectorVisible(true);
                window.UpdateLayout();

                buttons.Single(button => AutomationProperties.GetName(button) == "Open module catalog")
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Contains(shell.GetVisualDescendants(), control => control is CatalogView);

                shell.GetVisualDescendants().OfType<Button>()
                    .Single(button => AutomationProperties.GetName(button) == "Open local report")
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Contains(shell.GetVisualDescendants(), control => control is ReportView);

                shell.GetVisualDescendants().OfType<Button>()
                    .Single(button => AutomationProperties.GetName(button) == "Open Network module")
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Contains(shell.GetVisualDescendants(), control => control is SummaryView);
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static Window Show(Control view)
    {
        var window = new Window { Width = 1000, Height = 700, Content = view };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    private static SummarySnapshot Snapshot(bool hasResult, bool isRunning, bool isHistorical, string selectedProbeId = "network.link") =>
        new(
            "network",
            "Network",
            "0.1.0",
            new DiagnosticTargets("localhost", "https://localhost/"),
            isRunning,
            CanRun: !isRunning,
            CanCancel: isRunning,
            HasReport: hasResult,
            new DiagnosticSummary(
                new DiagnosticStatusCounts(3, 0, 0, 0, 0),
                "success",
                "Executed probes succeeded",
                "All executed probes succeeded."),
            [
                new ProbeSummaryItem("network.link", "Network link", "success", "Success", "Link active on wlan0.", 30, "wlan0", string.Equals(selectedProbeId, "network.link", StringComparison.Ordinal)),
                new ProbeSummaryItem("network.dns", "DNS resolution", "success", "Success", "Resolved 2 addresses.", 4, "localhost", string.Equals(selectedProbeId, "network.dns", StringComparison.Ordinal)),
                new ProbeSummaryItem("network.https", "HTTPS contact", "success", "Success", "HTTP 200 received.", 38, "https://localhost/", string.Equals(selectedProbeId, "network.https", StringComparison.Ordinal)),
            ],
            "Status message.",
            null)
        {
            HasResult = hasResult,
            IsHistorical = isHistorical,
            RunTimestampUtc = isHistorical ? "2026-12-19T10:22:00.000Z" : null,
        };
}
