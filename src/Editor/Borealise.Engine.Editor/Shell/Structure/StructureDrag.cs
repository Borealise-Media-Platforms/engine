// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Borealise.Engine.Editor.Shell.Structure;

/// <summary>
/// Dragging rows of the Structure tree to reparent: press a row, move a few pixels, release on another row to make the
/// object its child, or below the rows to move it to the root. The row under the pointer is lit while dragging; an
/// object cannot go under itself or its own children (<see cref="CanReparent"/>). Inside the tree only: no system drag.
/// </summary>
internal sealed class StructureDrag
{
    private const double Threshold = 5;

    private readonly Control _area;
    private readonly Panel _rows;
    private readonly Action<Guid, Guid?> _reparent;
    private readonly Action<Guid> _clicked;
    private (Guid Id, Point At)? _pressed;
    private bool _dragging;
    private StructureRow? _target;

    /// <param name="area">Where a drag can end (the scrolled area: below the rows means the root).</param>
    /// <param name="clicked">The button came up without a drag, and without Ctrl or Shift.</param>
    /// <param name="reparent">Moves the object (first id) under the second, or to the root (null).</param>
    public StructureDrag(Control area, Panel rows, Action<Guid, Guid?> reparent, Action<Guid> clicked)
    {
        (_area, _rows, _reparent, _clicked) = (area, rows, reparent, clicked);
        area.AddHandler(InputElement.PointerPressedEvent, Pressed, RoutingStrategies.Bubble, handledEventsToo: true);
        area.AddHandler(InputElement.PointerMovedEvent, Moved, RoutingStrategies.Bubble, handledEventsToo: true);
        area.AddHandler(InputElement.PointerReleasedEvent, Released, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>Whether <paramref name="moved"/> may go under <paramref name="parent"/> (null: the root): not under itself or its children.</summary>
    public static bool CanReparent(GameObject moved, GameObject? parent)
    {
        ArgumentNullException.ThrowIfNull(moved);
        for (var transform = parent?.Transform; transform is not null; transform = transform.Parent)
        {
            if (transform == moved.Transform)
            {
                return false;
            }
        }

        return parent is null ? moved.Transform.Parent is not null : moved.Transform.Parent != parent.Transform;
    }

    private void Pressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(_area);
        if (point.Properties.IsLeftButtonPressed && RowAt(e) is { } row)
        {
            _pressed = (row.Id, point.Position);
            e.Pointer.Capture(_area); // the drag goes on over other rows and past the panel's edge
        }
    }

    private void Moved(object? sender, PointerEventArgs e)
    {
        if (_pressed is not { } pressed)
        {
            return;
        }

        var at = e.GetPosition(_area);
        _dragging |= Math.Abs(at.X - pressed.At.X) + Math.Abs(at.Y - pressed.At.Y) > Threshold;
        if (_dragging)
        {
            Light(RowAt(e));
        }
    }

    private void Released(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressed is { } pressed && _dragging)
        {
            var target = RowAt(e);
            if (target?.Id != pressed.Id && _area.Bounds.WithX(0).WithY(0).Contains(e.GetPosition(_area)))
            {
                _reparent(pressed.Id, target?.Id);
            }
        }

        else if (_pressed is { } click && e.KeyModifiers == KeyModifiers.None && e.InitialPressMouseButton == Avalonia.Input.MouseButton.Left)
        {
            _clicked(click.Id);
        }

        Light(null);
        (_pressed, _dragging) = (null, false);
        e.Pointer.Capture(null);
    }

    /// <summary>The row under the pointer: by position, since the pointer is captured by the area while dragging.</summary>
    private StructureRow? RowAt(PointerEventArgs e) =>
        _rows.Children.OfType<StructureRow>().FirstOrDefault(row => new Rect(row.Bounds.Size).Contains(e.GetPosition(row)));

    private void Light(StructureRow? row)
    {
        if (ReferenceEquals(row, _target))
        {
            return;
        }

        _target?.ShowDropTarget(false);
        _target = row;
        _target?.ShowDropTarget(true);
    }
}
