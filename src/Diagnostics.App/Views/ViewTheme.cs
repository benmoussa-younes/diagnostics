// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Core.UI.Adwaita;

namespace Diagnostics.App.Views;

internal static class ViewTheme
{
    public static Border Frame(Expander expander)
    {
        ArgumentNullException.ThrowIfNull(expander);

        expander.HorizontalAlignment = HorizontalAlignment.Stretch;
        expander.Background = Brushes.Transparent;
        expander.BorderThickness = new Thickness(0);

        var border = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            BorderThickness = new Thickness(1),
            CornerRadius = ThemeResources.ResolveCornerRadius("SurfaceCornerRadius"),
            Child = expander,
        };
        ThemeResources.Bind(border, Border.BackgroundProperty, "SurfaceRaisedBrush");
        ThemeResources.Bind(border, Border.BorderBrushProperty, "RuleStrongBrush");
        return border;
    }

    public static Border Rule(double verticalMargin = 12)
    {
        var border = new Border
        {
            Height = 1,
            Margin = new Thickness(0, verticalMargin),
        };
        ThemeResources.Bind(border, Border.BackgroundProperty, "RuleBrush");
        return border;
    }
}
