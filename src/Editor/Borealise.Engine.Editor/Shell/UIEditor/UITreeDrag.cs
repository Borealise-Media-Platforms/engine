// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using PointerEventArgs = Avalonia.Input.PointerEventArgs;

namespace Borealise.Engine.Editor.Shell.UIEditor;

/// <summary>Dragging rows of the element tree: onto the middle of a row puts it inside, onto its upper or lower part before or after it.</summary>
internal sealed class UITreeDrag : Panel
{
    private readonly ListBox _tree;
    private readonly Border _mark = new() { IsHitTestVisible = false, IsVisible = false, BorderBrush = ShellTheme.Accent, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
    private readonly Func<int, int, int, bool, bool> _move;
    private (int Row, Point From, bool Started)? _drag;

    /// <param name="tree">The rows.</param>
    /// <param name="move">Moves the first row to the second: before it (-1), into it (0) or after it (1). The last says whether to do it or only to tell if it can be done.</param>
    public UITreeDrag(ListBox tree, Func<int, int, int, bool, bool> move)
    {
        (_tree, _move) = (tree, move);
        Children.AddRange([tree, _mark]);
        ClipToBounds = true;
        tree.AddHandler(PointerPressedEvent, (_, e) => _drag = e.GetCurrentPoint(tree).Properties.IsLeftButtonPressed && RowAt(e.GetPosition(this)) is { } row ? (row.Index, e.GetPosition(this), false) : null, RoutingStrategies.Tunnel);
        tree.AddHandler(PointerMovedEvent, OnMoved, RoutingStrategies.Tunnel);
        tree.AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel);
        tree.PointerCaptureLost += (_, _) => Stop();
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        var at = e.GetPosition(this);
        if (_drag is not { } drag || (!drag.Started && Math.Abs(at.Y - drag.From.Y) < 5))
        {
            return;
        }

        _drag = drag with { Started = true };
        _mark.IsVisible = false;
        if (Target(drag.Row, at) is { } target)
        {
            var inside = target.Where == 0;
            _mark.IsVisible = true;
            _mark.BorderThickness = inside ? new Thickness(1) : new Thickness(0, 2, 0, 0);
            _mark.Height = inside ? target.Box.Height : 2;
            _mark.Margin = new Thickness(0, target.Where > 0 ? target.Box.Bottom - 1 : target.Box.Y, 0, 0);
        }

        e.Handled = true;
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        var drag = _drag;
        Stop();
        if (drag is { Started: true } and { Row: var row } && Target(row, e.GetPosition(this)) is { } target)
        {
            _move(row, target.Row, target.Where, true);
            e.Handled = true;
        }
    }

    private void Stop() => (_drag, _mark.IsVisible) = (null, false);

    private (int Row, int Where, Rect Box)? Target(int moved, Point at)
    {
        if (RowAt(at) is not { } row)
        {
            return null;
        }

        var part = (at.Y - row.Box.Y) / row.Box.Height;
        var wanted = part < 0.3 ? -1 : part > 0.7 ? 1 : 0;
        foreach (var where in wanted == 0 ? new[] { 0, part < 0.5 ? -1 : 1 } : [wanted, 0]) // not into a button, so beside it
        {
            if (_move(moved, row.Index, where, false))
            {
                return (row.Index, where, row.Box);
            }
        }

        return null;
    }

    private (int Index, Rect Box)? RowAt(Point at)
    {
        foreach (var item in _tree.GetRealizedContainers())
        {
            if (item.TranslatePoint(default, this) is { } corner && at.Y >= corner.Y && at.Y < corner.Y + item.Bounds.Height)
            {
                return (_tree.IndexFromContainer(item), new Rect(corner, item.Bounds.Size));
            }
        }

        return null;
    }
}
