// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>
/// Tabs on one row whatever the window's width: those that do not fit are in the menu at its end, the wheel scrolls to them, and the chosen
/// tab comes into view. Wrapped to more rows they took the height the scene needs.
/// </summary>
internal sealed class TabRow : Panel
{
    private const double Step = 60;

    private readonly TabStrip _strip;
    private readonly ScrollViewer _scroll;
    private readonly Button _more;
    private readonly Control? _after;

    /// <param name="after">Stands right after the last tab.</param>
    public TabRow(TabStrip strip, Control? after = null)
    {
        (_strip, _after) = (strip, after);
        strip.ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel { Orientation = Orientation.Horizontal });
        _scroll = new ScrollViewer { Content = strip, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        _more = ToolBar.MoreButton("The other tabs", Open);
        (Background, ClipToBounds) = (ShellTheme.Chrome, true);
        Children.Add(_scroll);
        if (after is not null)
        {
            Children.Add(after);
        }

        Children.Add(_more);
        strip.SelectionChanged += (_, _) => (strip.SelectedItem as Control)?.BringIntoView();
    }

    /// <summary>A tab was chosen in the menu.</summary>
    public event Action<int>? Chosen;

    protected override Size MeasureOverride(Size availableSize)
    {
        var any = new Size(double.PositiveInfinity, availableSize.Height);
        _more.Measure(any);
        _after?.Measure(any);
        _scroll.Measure(any);
        var (tabs, after) = (_scroll.DesiredSize, _after?.DesiredSize.Width ?? 0);
        if (tabs.Width + after > availableSize.Width)
        {
            _scroll.Measure(new Size(Math.Max(0, availableSize.Width - after - _more.DesiredSize.Width), availableSize.Height));
        }

        return new Size(Math.Min(availableSize.Width, tabs.Width + after), tabs.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var after = _after?.DesiredSize.Width ?? 0;
        var tight = _strip.DesiredSize.Width + after > finalSize.Width + 0.5;
        var tabs = tight ? Math.Max(0, finalSize.Width - after - _more.DesiredSize.Width) : _strip.DesiredSize.Width;
        _scroll.Arrange(new Rect(0, 0, tabs, finalSize.Height));
        _after?.Arrange(new Rect(tabs, 0, after, finalSize.Height));
        _more.Arrange(tight ? new Rect(finalSize.Width - _more.DesiredSize.Width, 0, _more.DesiredSize.Width, finalSize.Height) : new Rect(finalSize.Width + 1000, 0, 0, 0)); // out of sight: hiding it here would ask for another layout
        return finalSize;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var by = (e.Delta.X != 0 ? e.Delta.X : e.Delta.Y) * Step;
        _scroll.Offset = _scroll.Offset.WithX(Math.Clamp(_scroll.Offset.X - by, 0, Math.Max(0, _scroll.Extent.Width - _scroll.Viewport.Width)));
        e.Handled = true;
    }

    /// <summary>The tabs that are not wholly in view.</summary>
    private void Open()
    {
        var (from, to) = (_scroll.Offset.X, _scroll.Offset.X + _scroll.Viewport.Width);
        List<MenuEntry> entries = [];
        foreach (var (tab, index) in _strip.Items.OfType<TabStripItem>().Select((t, i) => (t, i)))
        {
            if (tab.IsVisible && (tab.Bounds.Left < from - 1 || tab.Bounds.Right > to + 1))
            {
                entries.Add(new MenuEntry(NameOf(tab), Action: () => Chosen?.Invoke(index), Checked: index == _strip.SelectedIndex));
            }
        }

        ShellMenu.Open(_more, entries, action => action());
    }

    private static string NameOf(TabStripItem tab) => (tab.Content as ILogical)?.GetLogicalDescendants().OfType<TextBlock>().FirstOrDefault(t => t.FontFamily != ShellTheme.IconFont)?.Text ?? "";
}
