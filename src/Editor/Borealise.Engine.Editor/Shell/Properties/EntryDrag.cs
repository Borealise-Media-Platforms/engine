// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>Holds the entries of a list and lets them be dragged to another place by their grips. A line shows where one would go.</summary>
internal sealed class EntryDrag : Panel
{
    private readonly StackPanel _entries;
    private readonly Action<int, int> _move;
    private readonly Border _mark = new() { Height = 2, Background = ShellTheme.Accent, IsVisible = false, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Top };
    private int? _to;

    /// <param name="entries">One control for each entry, in their order.</param>
    /// <param name="move">Puts an entry before another; both counted before it is taken out.</param>
    public EntryDrag(StackPanel entries, Action<int, int> move)
    {
        (_entries, _move) = (entries, move);
        Children.AddRange([entries, _mark]);
    }

    /// <summary>What entry <paramref name="index"/> is dragged by.</summary>
    /// <param name="line">All of the entry.</param>
    public Control Grip(int index, Control line)
    {
        var grip = new Border
        {
            Width = 14, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.SizeNorthSouth), VerticalAlignment = VerticalAlignment.Stretch,
            Child = new TextBlock { Text = Icons.GripVertical, FontFamily = ShellTheme.IconFont, FontSize = 12, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(1, 6, 0, 0) },
        };
        ToolTip.SetTip(grip, "Drag to another place in the list");
        DockPanel.SetDock(grip, Dock.Left);
        var held = false;
        void Stop() => (held, _to, _mark.IsVisible, line.Opacity) = (false, null, false, 1);
        grip.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
            {
                held = true;
                e.Pointer.Capture(grip);
                e.Handled = true;
            }
        };
        grip.PointerMoved += (_, e) =>
        {
            if (held)
            {
                line.Opacity = 0.5;
                Aim(e.GetPosition(_entries).Y);
            }
        };
        grip.PointerReleased += (_, e) =>
        {
            var to = held ? _to : null;
            Stop();
            e.Pointer.Capture(null);
            if (to is { } place)
            {
                _move(index, place);
            }
        };
        grip.PointerCaptureLost += (_, _) => Stop();
        return grip;
    }

    private void Aim(double y)
    {
        var lines = _entries.Children;
        var to = 0;
        while (to < lines.Count && y > lines[to].Bounds.Center.Y)
        {
            to++;
        }

        _to = to;
        _mark.IsVisible = true;
        _mark.Margin = new Thickness(0, to < lines.Count ? lines[to].Bounds.Top : lines[^1].Bounds.Bottom - 2, 0, 0);
        lines[Math.Min(to, lines.Count - 1)].BringIntoView(); // a long list goes along
    }
}
