// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Services;
using EnginePoint = Borealise.Engine.Mathematics.Vector2;
using EngineRect = Borealise.Engine.Mathematics.Rect;

namespace Borealise.Engine.Editor.Shell.Sheets;

/// <summary>
/// The picture of the Sprite Cutter with its cuts over it. A drag on an empty place draws a cut, one on a cut moves it, one on a corner or a side
/// of the chosen cut resizes it, one on its pivot or a border line moves that. Alt+click cuts the shape under the mouse out exactly. The wheel goes
/// nearer, the middle button (or Space) moves the picture.
/// </summary>
internal sealed class SpriteCutCanvas : Control
{
    private const double Reach = 7, WheelStep = 1.2;
    private static readonly IPen CutPen = new Pen(new SolidColorBrush(Color.FromArgb(0xB0, 0x6F, 0xC3, 0xFF)), 1);
    private static readonly IPen ChosenPen = new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x30)), 2);
    private static readonly IPen PlanPen = new Pen(new SolidColorBrush(Color.FromArgb(0xD0, 0x7F, 0xE0, 0x7F)), 1, new DashStyle([4, 3], 0));
    private static readonly IPen BorderPen = new Pen(new SolidColorBrush(Color.FromRgb(0x7F, 0xE0, 0x7F)), 1);
    private static readonly IPen PixelPen = new Pen(new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)), 1);
    private static readonly IPen OutsidePen = new Pen(ShellTheme.Error, 2);
    private static readonly IBrush HandleBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x30));
    private static readonly IBrush Badge = new SolidColorBrush(Color.FromArgb(0xC0, 0x13, 0x14, 0x17));
    private readonly PictureZoom _zoom = new();
    private Grip? _grip;
    private EnginePoint _from;
    private EngineRect _was;
    private EnginePoint _moved;
    private Point? _pan;
    private bool _space;

    /// <summary>What a press took hold of.</summary>
    /// <param name="X">For a resize: -1 the left side, 1 the right one, 0 neither.</param>
    private sealed record Grip(Grab What, int X = 0, int Y = 0);

    private enum Grab
    {
        New,
        Move,
        Resize,
        Pivot,
        Border,
    }

    public SpriteCutCanvas()
    {
        (Focusable, ClipToBounds) = (true, true);
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    }

    public SpriteCutDocument? Document { get; set; }

    public Bitmap? Picture { get; set; }

    public SortedSet<int> Chosen { get; } = [];

    /// <summary>What a cutting that is being set up would give.</summary>
    public IReadOnlyList<EngineRect> Plan { get; set; } = [];

    /// <summary>Runs a change of the document, which then is a step to undo.</summary>
    public required Action<Action<SpriteCutDocument>> Change { get; init; }

    /// <summary>Another cut is chosen.</summary>
    public Action? ChosenChanged { get; init; }

    private EnginePoint View => new((float)Bounds.Width, (float)Bounds.Height);

    private EnginePoint Size => Document?.Size ?? EnginePoint.One;

    private int? Single => Chosen.Count == 1 && Document is { } d && Chosen.Min < d.Cuts.Count ? Chosen.Min : null;

    public void Fit() => Look(_zoom.Fit);

    public void Nearer(float factor) => Look(() => _zoom.By(factor, View / 2f, View, Size));

    /// <summary>Goes to a cut that cannot be seen well from here.</summary>
    public void Reveal(int cut)
    {
        if (Document is { } document && cut >= 0 && cut < document.Cuts.Count && !_zoom.IsFit && !new Rect(Bounds.Size).Contains(Place(document.Cuts[cut].Rect)))
        {
            Look(() => _zoom.Show(document.Cuts[cut].Rect, View, Size));
        }
    }

    public void ShowChosen()
    {
        if (Document is { } document && Chosen.Count > 0)
        {
            var rects = Chosen.Where(i => i < document.Cuts.Count).Select(i => document.Cuts[i].Rect).ToList();
            Look(() => _zoom.Show(EngineRect.FromMinMax(rects.Select(r => r.Min).Aggregate(EnginePoint.Min), rects.Select(r => r.Max).Aggregate(EnginePoint.Max)), View, Size));
        }
    }

    private void Look(Action change)
    {
        change();
        InvalidateVisual();
    }

    private Rect Place(EngineRect part)
    {
        var (rect, scale) = _zoom.Place(View, Size);
        return new Rect(rect.X + (part.X * scale), rect.Y + (part.Y * scale), part.Width * scale, part.Height * scale);
    }

    private EnginePoint Pixel(Point at)
    {
        var (rect, scale) = _zoom.Place(View, Size);
        return new EnginePoint(((float)at.X - rect.X) / scale, ((float)at.Y - rect.Y) / scale);
    }

    private static Point PivotAt(Rect place, EnginePoint pivot) => new(place.X + (pivot.X * place.Width), place.Bottom - (pivot.Y * place.Height));

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.FillRectangle(ShellTheme.ChromeDark, new Rect(Bounds.Size));
        if (Document is not { } document || Picture is not { } picture)
        {
            return;
        }

        var (rect, scale) = _zoom.Place(View, Size);
        var all = new Rect(rect.X, rect.Y, rect.Width, rect.Height);
        context.FillRectangle(ShellTheme.Behind, all);
        context.DrawImage(picture, new Rect(picture.Size), all);
        if (scale >= 10f)
        {
            Pixels(context, all, scale);
        }

        for (var i = 0; i < document.Cuts.Count; i++)
        {
            if (!Chosen.Contains(i))
            {
                context.DrawRectangle(document.IsOutside(document.Cuts[i]) ? OutsidePen : CutPen, Place(document.Cuts[i].Rect));
            }
        }

        foreach (var plan in Plan)
        {
            context.DrawRectangle(PlanPen, Place(plan));
        }

        foreach (var i in Chosen.Where(i => i < document.Cuts.Count))
        {
            DrawChosen(context, document, i, scale);
        }

        if (_grip is { What: Grab.New })
        {
            context.DrawRectangle(ChosenPen, Place(document.Fitted(EngineRect.FromMinMax(EnginePoint.Min(_from, _moved), EnginePoint.Max(_from, _moved)))));
        }

        var text = new FormattedText($"{scale * 100:0}%", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 11, Brushes.White);
        var at = new Point(6, Bounds.Height - text.Height - 8);
        context.FillRectangle(Badge, new Rect(at.X - 4, at.Y - 2, text.Width + 8, text.Height + 4), 3);
        context.DrawText(text, at);
    }

    private void DrawChosen(DrawingContext context, SpriteCutDocument document, int index, float scale)
    {
        var cut = document.Cuts[index];
        var place = Place(cut.Rect);
        context.DrawRectangle(document.IsOutside(cut) ? OutsidePen : ChosenPen, place);
        foreach (var (x, y) in Lines(cut))
        {
            var (line, along) = (Line(place, cut, x, y, scale), x != 0);
            context.DrawLine(BorderPen, along ? new Point(line, place.Y) : new Point(place.X, line), along ? new Point(line, place.Bottom) : new Point(place.Right, line));
        }

        var pivot = PivotAt(place, cut.Pivot);
        context.DrawEllipse(ShellTheme.ChromeDark, ChosenPen, pivot, 4, 4);
        if (Single == index)
        {
            foreach (var (x, y) in Sides)
            {
                context.FillRectangle(HandleBrush, new Rect(HandleAt(place, x, y) - new Point(3, 3), new Size(6, 6)));
            }
        }
    }

    private void Pixels(DrawingContext context, Rect all, float scale)
    {
        var seen = all.Intersect(new Rect(Bounds.Size));
        for (var x = all.X + (Math.Ceiling((seen.X - all.X) / scale) * scale); x <= seen.Right; x += scale)
        {
            context.DrawLine(PixelPen, new Point(x, seen.Y), new Point(x, seen.Bottom));
        }

        for (var y = all.Y + (Math.Ceiling((seen.Y - all.Y) / scale) * scale); y <= seen.Bottom; y += scale)
        {
            context.DrawLine(PixelPen, new Point(seen.X, y), new Point(seen.Right, y));
        }
    }

    private static readonly (int X, int Y)[] Sides = [(-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1)];

    private static Point HandleAt(Rect place, int x, int y) => new(place.X + ((x + 1) * place.Width / 2), place.Y + ((y + 1) * place.Height / 2));

    /// <summary>The border lines that there are: a frame of no width has none to take hold of.</summary>
    private static IEnumerable<(int X, int Y)> Lines(SpriteCut cut) =>
        new (int X, int Y, float Width)[] { (-1, 0, cut.Border.X), (0, -1, cut.Border.Y), (1, 0, cut.Border.Z), (0, 1, cut.Border.W) }.Where(l => l.Width > 0f).Select(l => (l.X, l.Y));

    private static double Line(Rect place, SpriteCut cut, int x, int y, float scale) => (x, y) switch
    {
        (-1, _) => place.X + (cut.Border.X * scale),
        (1, _) => place.Right - (cut.Border.Z * scale),
        (_, -1) => place.Y + (cut.Border.Y * scale),
        _ => place.Bottom - (cut.Border.W * scale),
    };

    /// <summary>What a press here would take hold of; null: nothing that is chosen.</summary>
    private Grip? GripAt(Point at)
    {
        if (Document is not { } document || Single is not { } index)
        {
            return null;
        }

        var cut = document.Cuts[index];
        var (place, scale) = (Place(cut.Rect), _zoom.Place(View, Size).Scale);
        bool Near(Point to) => Math.Abs(to.X - at.X) <= Reach && Math.Abs(to.Y - at.Y) <= Reach;
        var small = Math.Min(place.Width, place.Height) < Reach * 4;
        foreach (var (x, y) in Sides.Where(s => !small || (s.X != 0 && s.Y != 0)))
        {
            if (Near(HandleAt(place, x, y)) && (!small || !place.Contains(at))) // the inside of a small one is for moving it
            {
                return new Grip(Grab.Resize, x, y);
            }
        }

        if (!small && Near(PivotAt(place, cut.Pivot)))
        {
            return new Grip(Grab.Pivot);
        }

        foreach (var (x, y) in Lines(cut))
        {
            if (place.Contains(at) && Math.Abs((x != 0 ? at.X : at.Y) - Line(place, cut, x, y, scale)) <= 4)
            {
                return new Grip(Grab.Border, x, y);
            }
        }

        if (!small && place.Inflate(4).Contains(at) && !place.Deflate(4).Contains(at))
        {
            var (x, y) = (at.X <= place.X + 4 ? -1 : at.X >= place.Right - 4 ? 1 : 0, at.Y <= place.Y + 4 ? -1 : at.Y >= place.Bottom - 4 ? 1 : 0);
            return new Grip(Grab.Resize, x, y);
        }

        return null;
    }

    private static readonly Cursor Arrow = new(StandardCursorType.Arrow), Moving = new(StandardCursorType.SizeAll), Wide = new(StandardCursorType.SizeWestEast), High = new(StandardCursorType.SizeNorthSouth),
        Falling = new(StandardCursorType.TopLeftCorner), Rising = new(StandardCursorType.TopRightCorner), Hand = new(StandardCursorType.Hand), Drawing = new(StandardCursorType.Cross);

    private Cursor CursorFor(Grip? grip, EnginePoint pixel) => grip switch
    {
        { What: Grab.Pivot } => Hand,
        { X: not 0, Y: 0 } => Wide,
        { X: 0, Y: not 0 } => High,
        { X: not 0 } => grip.X == grip.Y ? Falling : Rising,
        _ => Document!.At(pixel) is >= 0 and var cut ? Chosen.Contains(cut) ? Moving : Arrow : Drawing,
    };

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        Focus();
        var point = e.GetCurrentPoint(this);
        if (Document is not { } document || Picture is null)
        {
            return;
        }

        e.Handled = true;
        e.Pointer.Capture(this);
        if (point.Properties.IsMiddleButtonPressed || (_space && point.Properties.IsLeftButtonPressed))
        {
            _pan = point.Position;
            return;
        }

        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        var pixel = Pixel(point.Position);
        (_from, _moved) = (pixel, pixel);
        var more = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift)) != 0;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            if (ShapeFinder.At(document.Picture, pixel) is { } shape)
            {
                var there = document.Cuts.FindIndex(c => c.Rect == shape);
                if (there < 0)
                {
                    Change(d => there = d.Add(shape));
                }

                Choose(there, more);
            }

            return;
        }

        if (!more && GripAt(point.Position) is { } grip)
        {
            (_grip, _was) = (grip, document.Cuts[Chosen.Min].Rect);
            return;
        }

        if (document.At(pixel) is >= 0 and var cut)
        {
            if (more || !Chosen.Contains(cut))
            {
                Choose(cut, more);
            }

            _grip = Chosen.Contains(cut) ? new Grip(Grab.Move) : null;
            return;
        }

        if (!more)
        {
            Chosen.Clear();
            ChosenChanged?.Invoke();
        }

        _grip = new Grip(Grab.New);
        InvalidateVisual();
    }

    private void Choose(int cut, bool more)
    {
        if (!more)
        {
            Chosen.Clear();
        }

        if (!Chosen.Add(cut))
        {
            Chosen.Remove(cut);
        }

        ChosenChanged?.Invoke();
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        var at = e.GetPosition(this);
        if (Document is not { } document)
        {
            return;
        }

        if (_pan is { } from)
        {
            _pan = at;
            Look(() => _zoom.Pan(new EnginePoint((float)(at.X - from.X), (float)(at.Y - from.Y)), Size));
            return;
        }

        var pixel = Pixel(at);
        if (_grip is not { } grip)
        {
            Cursor = _space ? Hand : CursorFor(GripAt(at), pixel);
            return;
        }

        if (grip.What == Grab.New)
        {
            _moved = pixel;
            InvalidateVisual();
            return;
        }

        if (grip.What == Grab.Move)
        {
            var by = pixel - _from;
            var whole = new EnginePoint(MathF.Round(by.X), MathF.Round(by.Y));
            if (whole != EnginePoint.Zero)
            {
                var before = document.Cuts[Chosen.Min].Rect.Position;
                Change(d => d.Move(Chosen, whole));
                _from += document.Cuts[Chosen.Min].Rect.Position - before; // at an edge the mouse goes on alone, and takes them along when it is back
            }

            return;
        }

        Change(d => d.Change([Chosen.Min], c => grip.What switch
        {
            Grab.Resize => c with { Rect = Resized(d, grip, pixel) },
            Grab.Pivot => c with { Pivot = PivotOf(c.Rect, pixel) },
            _ => c with
            {
                Border = (grip.X, grip.Y) switch
                {
                    (-1, _) => c.Border with { X = Side(pixel.X - c.Rect.X, c.Rect.Width - c.Border.Z) },
                    (1, _) => c.Border with { Z = Side(c.Rect.X + c.Rect.Width - pixel.X, c.Rect.Width - c.Border.X) },
                    (_, -1) => c.Border with { Y = Side(pixel.Y - c.Rect.Y, c.Rect.Height - c.Border.W) },
                    _ => c.Border with { W = Side(c.Rect.Y + c.Rect.Height - pixel.Y, c.Rect.Height - c.Border.Y) },
                },
            },
        }));
    }

    /// <summary>At least one pixel: with none there would be no line left to pull.</summary>
    private static float Side(float width, float most) => Math.Clamp(MathF.Round(width), MathF.Min(1f, most), MathF.Max(0f, most));

    private EngineRect Resized(SpriteCutDocument document, Grip grip, EnginePoint to)
    {
        var (min, max) = (_was.Min, _was.Max);
        (min.X, max.X) = grip.X switch { < 0 => (MathF.Min(to.X, max.X - 1f), max.X), > 0 => (min.X, MathF.Max(to.X, min.X + 1f)), _ => (min.X, max.X) };
        (min.Y, max.Y) = grip.Y switch { < 0 => (MathF.Min(to.Y, max.Y - 1f), max.Y), > 0 => (min.Y, MathF.Max(to.Y, min.Y + 1f)), _ => (min.Y, max.Y) };
        return document.Fitted(EngineRect.FromMinMax(min, max));
    }

    /// <summary>The nearest half of a pixel: between two of them, or in the middle of one.</summary>
    private static EnginePoint PivotOf(EngineRect rect, EnginePoint at)
    {
        static float Snap(float part, float pixels) => MathF.Round(part * 2f) / (pixels * 2f);
        return new EnginePoint(Snap(at.X - rect.X, rect.Width), Snap(rect.Y + rect.Height - at.Y, rect.Height));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerReleased(e);
        var grip = _grip;
        (_grip, _pan) = (null, null);
        var drawn = EngineRect.FromMinMax(EnginePoint.Min(_from, _moved), EnginePoint.Max(_from, _moved));
        if (grip is { What: Grab.New } && Document is { } document && drawn.Width * _zoom.Place(View, Size).Scale > 3f && drawn.Height * _zoom.Place(View, Size).Scale > 3f
            && drawn.Overlaps(new EngineRect(EnginePoint.Zero, document.Size)))
        {
            var made = 0;
            Change(d => made = d.Add(drawn));
            Choose(made, more: false);
        }

        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var at = e.GetPosition(this);
        Look(() => _zoom.By((float)Math.Pow(WheelStep, e.Delta.Y), new EnginePoint((float)at.X, (float)at.Y), View, Size));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 8 : 1;
        EnginePoint? by = e.Key switch
        {
            Avalonia.Input.Key.Left => new(-step, 0),
            Avalonia.Input.Key.Right => new(step, 0),
            Avalonia.Input.Key.Up => new(0, -step),
            Avalonia.Input.Key.Down => new(0, step),
            _ => null,
        };
        if (by is { } move && Chosen.Count > 0)
        {
            Change(d => d.Move(Chosen, move));
            e.Handled = true;
        }
        else if (e.Key == Avalonia.Input.Key.Space)
        {
            (_space, Cursor, e.Handled) = (true, Hand, true);
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyUp(e);
        if (e.Key == Avalonia.Input.Key.Space)
        {
            (_space, Cursor, e.Handled) = (false, Arrow, true);
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _space = false;
    }
}
