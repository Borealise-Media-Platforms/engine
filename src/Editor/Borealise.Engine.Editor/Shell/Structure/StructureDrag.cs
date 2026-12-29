// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Structure;

/// <summary>
/// Dragging rows of the Structure tree to change the order and the parents: press a row, move a few pixels, release on the
/// middle of another row to make the object its child, or between two rows to put it there. A line shows where it lands, as far in as
/// what it lands among; under the last child of something the pointer's place from the left says how far out it goes.
/// Below the rows is the end of the scene. Near the top and the bottom the tree scrolls, and a closed row the pointer rests on opens.
/// Past the tree's edge it can be dropped on a field of Properties. No system drag.
/// </summary>
internal sealed class StructureDrag
{
    private const double Threshold = 5, ScrollEdge = 22;
    private const int OpenAfter = 23; // ticks of the timer, about 0.7 s

    private readonly ScrollViewer _area;
    private readonly Panel _rows;
    private readonly Border _landing;
    private readonly Func<Guid, Guid?, TreePlace, bool, bool> _put;
    private readonly Action<Guid> _clicked, _open;
    private readonly Func<Guid, GameObject?> _find;
    private readonly DispatcherTimer _timer;
    private (Guid Id, Point At)? _pressed;
    private bool _dragging;
    private Point _at;
    private StructureRow? _lit;
    private (Guid Id, int Ticks) _resting;

    /// <param name="area">Where a drag can end (below the rows means the end of the scene).</param>
    /// <param name="landing">The line between rows, in the same place as <paramref name="rows"/>.</param>
    /// <param name="put">Puts the object (first id) next to or into the second, or at the end of the scene (null). The last says whether to do it or only to tell if it can be done.</param>
    /// <param name="clicked">The button came up without a drag, and without Ctrl or Shift.</param>
    /// <param name="find">The object of a row, to give to a field in Properties (<see cref="ObjectDrop"/>).</param>
    /// <param name="open">Opens a closed row.</param>
    public StructureDrag(ScrollViewer area, Panel rows, Border landing, Func<Guid, Guid?, TreePlace, bool, bool> put, Action<Guid> clicked, Func<Guid, GameObject?> find, Action<Guid> open)
    {
        (_area, _rows, _landing, _put, _clicked, _find, _open) = (area, rows, landing, put, clicked, find, open);
        area.AddHandler(InputElement.PointerPressedEvent, Pressed, RoutingStrategies.Bubble, handledEventsToo: true);
        area.AddHandler(InputElement.PointerMovedEvent, Moved, RoutingStrategies.Bubble, handledEventsToo: true);
        area.AddHandler(InputElement.PointerReleasedEvent, Released, RoutingStrategies.Bubble, handledEventsToo: true);
        area.PointerCaptureLost += (_, _) => Cancel();
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Input, (_, _) => Tick());
        _timer.Stop();
    }

    /// <summary>
    /// What a pointer at <paramref name="part"/> of a row's height (0 top, 1 bottom) means: a quarter at each end is for between
    /// the rows, the rest for into it. Under an open row that is above its first child.
    /// </summary>
    public static TreePlace PlaceIn(double part, bool? open) => part switch
    {
        < 0.25 => TreePlace.Before,
        > 0.75 => open == true ? TreePlace.InsideFirst : TreePlace.After,
        _ => TreePlace.Inside,
    };

    /// <summary>Under a row whose next one is further out, the depth the pointer is at: never further in than the row, nor out than the next.</summary>
    public static int DepthAt(double x, int row, int next) => Math.Clamp((int)Math.Floor((x - StructureRow.Indent) / StructureRow.Step), Math.Min(next, row), row);

    /// <summary>Ends a drag without moving anything; false when there was none.</summary>
    public bool Cancel()
    {
        var was = _dragging;
        (_pressed, _dragging) = (null, false);
        _timer.Stop();
        ObjectDrop.Unlight();
        Show(null);
        return was;
    }

    private void Pressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(_area);
        if (point.Properties.IsLeftButtonPressed && RowAt(e.GetPosition(_rows)) is { } row && row.PressedAt == e.Timestamp)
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

        _at = e.GetPosition(_area);
        if (!_dragging && Math.Abs(_at.X - pressed.At.X) + Math.Abs(_at.Y - pressed.At.Y) > Threshold)
        {
            _dragging = true;
            _resting = default;
            _timer.Start();
        }

        if (_dragging)
        {
            Show(Landing());
            if (!IsInside && _find(pressed.Id) is { } dragged)
            {
                ObjectDrop.Over(e, _area, dragged);
            }
            else
            {
                ObjectDrop.Unlight();
            }
        }
    }

    private void Released(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressed is { } pressed)
        {
            _at = e.GetPosition(_area);
            var (dragging, landing) = (_dragging, _dragging ? Landing() : null);
            Cancel();
            if (landing is { } place)
            {
                _put(pressed.Id, place.At, place.Place, true);
            }
            else if (dragging && !IsInside && _find(pressed.Id) is { } dragged)
            {
                ObjectDrop.Drop(e, _area, dragged);
            }
            else if (!dragging && e.KeyModifiers == KeyModifiers.None && e.InitialPressMouseButton == Avalonia.Input.MouseButton.Left)
            {
                _clicked(pressed.Id);
            }
        }

        e.Pointer.Capture(null);
    }

    private bool IsInside => new Rect(_area.Bounds.Size).Contains(_at);

    /// <summary>While dragging, also with the pointer still: scrolls at the edges and opens the row it rests on.</summary>
    private void Tick()
    {
        if (!_dragging || !IsInside)
        {
            _resting = default;
            return;
        }

        var by = _at.Y < ScrollEdge ? _at.Y - ScrollEdge : _at.Y > _area.Bounds.Height - ScrollEdge ? _at.Y - _area.Bounds.Height + ScrollEdge : 0;
        if (by != 0)
        {
            _area.Offset = _area.Offset.WithY(Math.Clamp(_area.Offset.Y + (by * 0.6), 0, Math.Max(0, _area.Extent.Height - _area.Viewport.Height)));
        }

        var landing = Landing();
        Show(landing);
        var closed = landing is { Place: TreePlace.Inside, Row: { Open: false, Pinned: false } row } ? row.Id : Guid.Empty;
        _resting = closed == _resting.Id ? (closed, _resting.Ticks + 1) : (closed, 0);
        if (closed != Guid.Empty && _resting.Ticks == OpenAfter)
        {
            _open(closed);
        }
    }

    /// <summary>Where the dragged object would land now; null outside the tree and where it cannot go.</summary>
    private (Guid? At, TreePlace Place, StructureRow? Row, double Y, int Depth)? Landing()
    {
        if (_pressed is not { } pressed || !IsInside || _area.TranslatePoint(_at, _rows) is not { } at)
        {
            return null;
        }

        var rows = _rows.Children.OfType<StructureRow>().ToList();
        var index = rows.FindIndex(r => at.Y >= r.Bounds.Top && at.Y < r.Bounds.Bottom);
        (Guid? At, TreePlace Place, StructureRow? Row, double Y, int Depth) found;
        if (index < 0)
        {
            found = rows.Find(r => !r.Pinned) is { } first && at.Y < first.Bounds.Top
                ? (first.Id, TreePlace.Before, null, first.Bounds.Top, 0)
                : (null, TreePlace.After, null, _rows.Bounds.Height, 0);
        }
        else
        {
            var row = rows[index];
            var place = row.Pinned ? TreePlace.Inside : PlaceIn((at.Y - row.Bounds.Top) / row.Bounds.Height, row.Open);
            found = place switch
            {
                TreePlace.Before => (row.Id, place, null, row.Bounds.Top, row.Depth),
                TreePlace.InsideFirst => (row.Id, place, null, row.Bounds.Bottom, row.Depth + 1),
                TreePlace.After => After(row, index + 1 < rows.Count ? rows[index + 1].Depth : 0),
                _ => (row.Id, place, row, 0, 0),
            };
        }

        return _put(pressed.Id, found.At, found.Place, false) ? found : null;

        (Guid? At, TreePlace Place, StructureRow? Row, double Y, int Depth) After(StructureRow row, int next)
        {
            var (id, depth) = (row.Id, DepthAt(at.X, row.Depth, next));
            for (var up = row.Depth; up > depth && _find(id)?.Transform.Parent is { } parent; up--)
            {
                id = parent.GameObject.Id;
            }

            return (id, TreePlace.After, null, row.Bounds.Bottom, depth);
        }
    }

    private StructureRow? RowAt(Point at) => _rows.Children.OfType<StructureRow>().FirstOrDefault(row => row.Bounds.Contains(at));

    private void Show((Guid? At, TreePlace Place, StructureRow? Row, double Y, int Depth)? landing)
    {
        if (!ReferenceEquals(landing?.Row, _lit))
        {
            _lit?.ShowDropTarget(false);
            _lit = landing?.Row;
            _lit?.ShowDropTarget(true);
        }

        _landing.IsVisible = landing is { Row: null };
        if (landing is { Row: null } between)
        {
            _landing.Margin = new Thickness(StructureRow.Indent + (between.Depth * StructureRow.Step), Math.Max(0, between.Y - 1), 0, 0);
        }
    }
}
