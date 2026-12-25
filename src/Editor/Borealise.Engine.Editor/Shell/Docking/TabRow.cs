// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>
/// Tabs on one row whatever the window's width: what does not fit is reached with the wheel, and the chosen tab scrolls
/// into view. Wrapped to more rows they took the height the scene needs.
/// </summary>
internal sealed class TabRow : ScrollViewer
{
    private const double Step = 60;

    public TabRow(TabStrip strip)
    {
        strip.ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel { Orientation = Orientation.Horizontal });
        (Content, Background) = (strip, ShellTheme.Chrome);
        (HorizontalScrollBarVisibility, VerticalScrollBarVisibility) = (ScrollBarVisibility.Hidden, ScrollBarVisibility.Disabled);
        strip.SelectionChanged += (_, _) => (strip.SelectedItem as Control)?.BringIntoView();
    }

    /// <summary>Fluent's theme for scroll viewers: a subclass would otherwise get none and show nothing.</summary>
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var by = (e.Delta.X != 0 ? e.Delta.X : e.Delta.Y) * Step;
        Offset = Offset.WithX(Math.Clamp(Offset.X - by, 0, Math.Max(0, Extent.Width - Viewport.Width)));
        e.Handled = true;
    }
}
