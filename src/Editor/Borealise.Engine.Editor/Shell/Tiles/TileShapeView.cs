// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Borealise.Engine.Editor.Shell.Tiles;

/// <summary>What of a tile is solid, drawn over it; small as a button's picture, or large to drag its corners.</summary>
internal sealed class TileShapeView : Control
{
    private const double Handle = 6;
    private static readonly IBrush Solid = new SolidColorBrush(Color.FromArgb(0x80, 0x3A, 0xA0, 0xFF));
    private static readonly IPen Edge = new Pen(new SolidColorBrush(Color.FromRgb(0x7A, 0xC4, 0xFF)), 1.5);
    private static readonly IPen Frame = new Pen(new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)), 1);
    private static readonly IBrush Behind = new SolidColorBrush(Color.FromRgb(0x2A, 0x2C, 0x32));
    private int _dragged = -1;

    /// <summary>The corners, from (0, 0) at the bottom left to (1, 1).</summary>
    public IReadOnlyList<Mathematics.Vector2> Points { get; set; } = [];

    /// <summary>The picture under it: the sheet and the tile's place in it.</summary>
    public (Bitmap Sheet, Rect Source)? Tile { get; set; }

    /// <summary>A corner is dragged there.</summary>
    public Func<int, Mathematics.Vector2, bool>? Moved { get; set; }

    /// <summary>A double click on a side puts a corner before this one.</summary>
    public Func<int, Mathematics.Vector2, bool>? Added { get; set; }

    /// <summary>A right click takes a corner out.</summary>
    public Func<int, bool>? Removed { get; set; }

    /// <summary>A drag ended.</summary>
    public Action? Done { get; set; }

    /// <summary>Fills and outlines a shape in a rectangle.</summary>
    public static void Draw(DrawingContext context, Rect at, IReadOnlyList<Mathematics.Vector2> points, bool edges = true)
    {
        if (points.Count < 3)
        {
            return;
        }

        var shape = new StreamGeometry();
        using (var pen = shape.Open())
        {
            pen.BeginFigure(On(at, points[0]), true);
            foreach (var point in points.Skip(1))
            {
                pen.LineTo(On(at, point));
            }

            pen.EndFigure(true);
        }

        context.DrawGeometry(Solid, edges ? Edge : null, shape);
    }

    private static Point On(Rect at, Mathematics.Vector2 point) => new(at.X + (point.X * at.Width), at.Bottom - (point.Y * at.Height));

    private Rect Room => new Rect(Bounds.Size).Deflate(Moved is null ? 3 : Handle + 2);

    private Mathematics.Vector2 At(Point point) => new((float)Math.Clamp((point.X - Room.X) / Room.Width, 0, 1), (float)Math.Clamp((Room.Bottom - point.Y) / Room.Height, 0, 1));

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var room = Room;
        context.FillRectangle(Moved is null ? Brushes.Transparent : Behind, new Rect(Bounds.Size));
        if (Tile is { } tile)
        {
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
            {
                context.DrawImage(tile.Sheet, tile.Source, room);
            }
        }

        context.DrawRectangle(Frame, room);
        Draw(context, room, Points);
        if (Moved is null)
        {
            return;
        }

        foreach (var point in Points)
        {
            context.DrawEllipse(Brushes.White, Edge, On(room, point), Handle * 0.7, Handle * 0.7);
        }
    }

    private int Corner(Point at) => Points.ToList().FindIndex(p => Point.Distance(On(Room, p), at) < Handle * 1.6);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        if (Moved is null)
        {
            return;
        }

        var at = e.GetPosition(this);
        var corner = Corner(at);
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
        {
            if (corner >= 0 && Removed?.Invoke(corner) == true)
            {
                Done?.Invoke();
            }
        }
        else if (corner >= 0)
        {
            _dragged = corner;
            e.Pointer.Capture(this);
        }
        else if (e.ClickCount == 2 && Points.Count > 2)
        {
            var side = Enumerable.Range(0, Points.Count).MinBy(i => Off(at, On(Room, Points[i]), On(Room, Points[(i + 1) % Points.Count])));
            if (Added?.Invoke(side + 1, At(at)) == true)
            {
                Done?.Invoke();
            }
        }

        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        if (_dragged >= 0)
        {
            Moved?.Invoke(_dragged, At(e.GetPosition(this)));
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragged >= 0)
        {
            _dragged = -1;
            Done?.Invoke();
        }
    }

    private static double Off(Point point, Point a, Point b)
    {
        var way = b - a;
        var length = (way.X * way.X) + (way.Y * way.Y);
        var along = length == 0 ? 0 : Math.Clamp((((point.X - a.X) * way.X) + ((point.Y - a.Y) * way.Y)) / length, 0, 1);
        return Point.Distance(point, a + (way * along));
    }
}
