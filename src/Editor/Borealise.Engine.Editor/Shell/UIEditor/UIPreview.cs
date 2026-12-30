// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.UI;
using EngineRect = Borealise.Engine.Mathematics.Rect;
using EnginePoint = Borealise.Engine.Mathematics.Vector2;
using PointerEventArgs = Avalonia.Input.PointerEventArgs;

namespace Borealise.Engine.Editor.Shell.UIEditor;

/// <summary>
/// The layout's preview, edited with the mouse: a click selects (Shift: several), a drag moves, the handles resize. What moves meets
/// the edges and middles of its neighbours (not with Alt held). In a row, a column or a grid a drag changes the order. Esc gives a drag up.
/// Ctrl and the wheel go nearer, the middle button (or Space and a drag) moves the picture. A picture dropped from the Project panel becomes an element.
/// </summary>
internal sealed class UIPreview : CapturedImage, Assets.IAssetTarget
{
    private const double Handle = 8, StartsAfter = 4, Reach = 6, WheelStep = 60, GridFrom = 8, Rim = 8;
    private static readonly Pen PixelLine = new(new SolidColorBrush(Avalonia.Media.Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1);
    private static readonly IBrush Badge = new SolidColorBrush(Avalonia.Media.Color.FromArgb(0xB0, 0, 0, 0));
    private static readonly IBrush Accent = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x3B, 0x9C, 0xFF));
    private static readonly Pen Outline = new(Accent, 1.5), Guide = new(new SolidColorBrush(Avalonia.Media.Color.FromRgb(0xFF, 0x4D, 0x9D)), 1), HoverPen = new(new SolidColorBrush(Avalonia.Media.Color.FromArgb(0x90, 0x3B, 0x9C, 0xFF)), 1);
    private static readonly Pen Place = new(new SolidColorBrush(Avalonia.Media.Color.FromRgb(0xFF, 0xC8, 0x3D)), 3);
    private static readonly IBrush Ghost = new SolidColorBrush(Avalonia.Media.Color.FromArgb(0x40, 0x3B, 0x9C, 0xFF));
    private static readonly Pen WayPen = new(new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x4A, 0xD6, 0x8C)), 2), FaintWay = new(new SolidColorBrush(Avalonia.Media.Color.FromArgb(0x70, 0x4A, 0xD6, 0x8C)), 1);
    private static readonly Pen HeldPen = new(Place.Brush, 1, DashStyle.Dash);
    private static readonly (UIEdges Edges, double X, double Y, StandardCursorType Cursor)[] Handles =
    [
        (UIEdges.Left | UIEdges.Top, 0, 0, StandardCursorType.TopLeftCorner), (UIEdges.Top, 0.5, 0, StandardCursorType.TopSide), (UIEdges.Right | UIEdges.Top, 1, 0, StandardCursorType.TopRightCorner),
        (UIEdges.Left, 0, 0.5, StandardCursorType.LeftSide), (UIEdges.Right, 1, 0.5, StandardCursorType.RightSide),
        (UIEdges.Left | UIEdges.Bottom, 0, 1, StandardCursorType.BottomLeftCorner), (UIEdges.Bottom, 0.5, 1, StandardCursorType.BottomSide), (UIEdges.Right | UIEdges.Bottom, 1, 1, StandardCursorType.BottomRightCorner),
    ];

    private readonly Dictionary<StandardCursorType, Cursor> _cursors = [];
    private readonly PictureZoom _zoom = new();
    private Point? _pan;
    private Point _file;
    private Drag? _drag;
    private UIElement? _hover;
    private (float? X, float? Y) _guides;
    private (UIElement Holder, Point At, string Name)? _drop;
    private (UIElement Holder, int Index)? _into;

    /// <summary>What a press began: the elements with where they were, and the sides that move.</summary>
    /// <param name="Over">What held things there at the start: as long as the pointer is over it, nothing gets another parent.</param>
    private sealed record Drag(Point From, UIEdges Edges, List<(UIElement Element, EngineRect Was)> Moving, UIElement? Over)
    {
        public bool Started { get; set; }

        /// <summary>Shift is held: what is pulled stays in the shape it had.</summary>
        public bool KeepsShape { get; set; }

        /// <summary>Where the pointer is now, from where it began, in layout pixels.</summary>
        public EnginePoint By { get; set; }

        /// <summary>Where the drag has put each of them: the layout knows it only a frame later.</summary>
        public Dictionary<UIElement, EngineRect> Now { get; } = Moving.ToDictionary(m => m.Element, m => m.Was);

        public List<UIElement> Elements { get; } = [.. Moving.Select(m => m.Element)];
    }

    public UIPreview() => Focusable = true;

    /// <summary>Why a file cannot be dropped here; null: it can.</summary>
    public Func<Assets.ProjectEntry, string?>? FileRefused { get; set; }

    /// <summary>A file of the Project panel was dropped at a point of the layout.</summary>
    public event Action<Assets.ProjectEntry, EnginePoint>? FileDropped;

    /// <summary>Space is held: a drag moves the picture.</summary>
    public bool Grabs
    {
        get;
        set
        {
            field = value;
            Cursor = value ? Shape(StandardCursorType.Hand) : Cursor.Default;
        }
    }

    public void ShowAll() => Look(_zoom.Fit);

    /// <summary>One pixel of the picture for one of the screen.</summary>
    public void ShowActual() => Look(() => _zoom.To(1f, View / 2f, View, PictureSize));

    public void ShowSelected()
    {
        if (Document?.Selected is { } selected)
        {
            var b = selected.Bounds;
            Look(() => _zoom.Show(new EngineRect(b.X * LayoutScale, b.Y * LayoutScale, b.Width * LayoutScale, b.Height * LayoutScale), View, PictureSize));
        }
    }

    private EnginePoint View => new((float)Bounds.Width, (float)Bounds.Height);

    private EnginePoint PictureSize => Picture is { } size ? new EnginePoint(size.Width, size.Height) : EnginePoint.Zero;

    private void Look(Action change)
    {
        change();
        RenderOptions.SetBitmapInterpolationMode(this, Fit().Scale >= 2 ? Avalonia.Media.Imaging.BitmapInterpolationMode.None : Avalonia.Media.Imaging.BitmapInterpolationMode.Unspecified);
        InvalidateVisual();
    }

    protected override (Rect Rect, double Scale) Fit()
    {
        if (Picture is null)
        {
            return base.Fit();
        }

        var (rect, scale) = _zoom.Place(View, PictureSize);
        return (new Rect(rect.X, rect.Y, rect.Width, rect.Height), scale);
    }

    void Assets.IAssetTarget.At(PixelPoint screen) => _file = this.PointToClient(screen);

    string? Assets.IAssetTarget.Refuses(Assets.ProjectEntry file) => !Holds(_file) ? "Drop it on the picture" : FileRefused?.Invoke(file);

    void Assets.IAssetTarget.Take(Assets.ProjectEntry file) => FileDropped?.Invoke(file, ToLayout(_file));

    void Assets.IAssetTarget.Light(string? refusal) => DropAt(_file, whole: false, refusal ?? "Image");

    void Assets.IAssetTarget.Unlight() => DropAt(null, whole: false, "");

    public UILayoutDocument? Document { get; set; }

    /// <summary>Pixels of the picture for one of the layout: a layout that fits every screen is drawn larger or smaller.</summary>
    public float LayoutScale { get; set; } = 1f;

    /// <summary>Where the picture is, and this control's pixels for one of the layout.</summary>
    private (Rect Rect, double Scale) OnPicture()
    {
        var (rect, scale) = Fit();
        return (rect, scale * LayoutScale);
    }

    /// <summary>Draws where a gamepad goes from each element; the selected one's in full, the others faint.</summary>
    public bool ShowsWays
    {
        get;
        set
        {
            field = value;
            FindWays();
        }
    }

    private IReadOnlyList<UIFocusWay> _ways = [];

    /// <summary>After the layout moved.</summary>
    public void FindWays()
    {
        _ways = ShowsWays && Document is { } document ? UIFocusWays.All(document.Root) : [];
        InvalidateVisual();
    }

    private static void DrawWay(DrawingContext context, UIFocusWay way, Rect from, Rect to, bool strong)
    {
        var (dx, dy) = way.Direction switch { Key.Up => (0, -1), Key.Down => (0, 1), Key.Left => (-1, 0), _ => (1, 0) };
        // Beside the middle, so that the way back is another line.
        var aside = new Point(dy * 5, -dx * 5);
        var start = from.Center + new Point(dx * from.Width / 2, dy * from.Height / 2) + aside;
        var end = to.Center - new Point(dx * to.Width / 2, dy * to.Height / 2) + aside;
        var pen = strong ? way.IsChosen ? Place : WayPen : FaintWay;
        context.DrawLine(pen, start, end);
        var length = Math.Max(1, Point.Distance(start, end));
        var back = (start - end) * (8 / length);
        var across = new Point(-back.Y, back.X) * 0.6;
        context.DrawLine(pen, end, end + back + across);
        context.DrawLine(pen, end, end + back - across);
    }

    /// <summary>Something moved: the picture is out of date.</summary>
    public event Action? Changing;

    /// <summary>A drag is over: one undo step.</summary>
    public event Action? Changed;

    /// <summary>The right button, at a point of the layout, after the element there was selected.</summary>
    public event Action<EnginePoint>? MenuAsked;

    /// <summary>Whether a point of this control is on the layout's picture.</summary>
    public bool Holds(Point at) => Document is not null && OnPicture().Rect.Contains(at);

    /// <summary>Shows what would hold a thing of the palette dropped here; null when nothing is dragged.</summary>
    public void DropAt(Point? at, bool whole, string name)
    {
        _drop = at is { } point && Document is { } document && Holds(point) ? (whole ? document.Root : document.HolderAt(ToLayout(point)), point, name) : null;
        InvalidateVisual();
    }

    /// <summary>A point of this control in layout pixels.</summary>
    public EnginePoint ToLayout(Point at)
    {
        var (image, scale) = OnPicture();
        return new EnginePoint((float)((at.X - image.X) / scale), (float)((at.Y - image.Y) / scale));
    }

    /// <summary>Gives up the drag in progress; false when there is none.</summary>
    public bool Cancel()
    {
        if (_drag is not { } drag)
        {
            return false;
        }

        _drag = null;
        _into = null;
        _guides = default;
        if (drag.Started)
        {
            Document?.Revert();
            Changing?.Invoke();
        }

        InvalidateVisual();
        return true;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Document is not { } document)
        {
            return;
        }

        DrawPixels(context);
        var (image, scale) = OnPicture();
        Rect On(EngineRect r) => new(image.X + (r.X * scale), image.Y + (r.Y * scale), r.Width * scale, r.Height * scale);
        if (_hover is { } hover && _drag is null && !document.Selection.Contains(hover) && IsInside(hover, document.Root)) // gone after an undo or a delete
        {
            context.DrawRectangle(HoverPen, On(hover.Bounds));
        }

        foreach (var way in _ways)
        {
            DrawWay(context, way, On(way.From.Bounds), On(way.To.Bounds), document.Selection.Contains(way.From));
        }

        foreach (var element in document.Selection)
        {
            context.DrawRectangle(Outline, On(element.Bounds));
        }

        if (document.Selected is { } selected && selected != document.Root)
        {
            var box = On(selected.Bounds);
            foreach (var (edges, x, y, _) in Handles.Where(h => Pulls(selected, h.Edges)))
            {
                context.DrawRectangle(Brushes.White, Outline, new Rect(box.X + (box.Width * x) - (Handle / 2), box.Y + (box.Height * y) - (Handle / 2), Handle, Handle));
            }

            if (UIPlacement.IsFree(selected))
            {
                var area = On(selected.Parent!.ContentBounds); // the point it is tied to
                var middle = box.Center;
                if (!selected.Right.IsAuto)
                {
                    HeldEdge(context, new Point(area.Right, middle.Y), new Point(box.Right, middle.Y));
                }

                if (UIPlacement.HoldsWidth(selected))
                {
                    HeldEdge(context, new Point(area.X, middle.Y), new Point(box.X, middle.Y));
                }

                if (!selected.Bottom.IsAuto)
                {
                    HeldEdge(context, new Point(middle.X, area.Bottom), new Point(middle.X, box.Bottom));
                }

                if (UIPlacement.HoldsHeight(selected))
                {
                    HeldEdge(context, new Point(middle.X, area.Y), new Point(middle.X, box.Y));
                }

                if (selected.Right.IsAuto && selected.Bottom.IsAuto)
                {
                    var at = new Point(area.X + (area.Width * selected.Anchor.X), area.Y + (area.Height * selected.Anchor.Y));
                    context.DrawLine(Place, at - new Point(6, 0), at + new Point(6, 0));
                    context.DrawLine(Place, at - new Point(0, 6), at + new Point(0, 6));
                }
            }
        }

        if (_drop is { } drop)
        {
            context.DrawRectangle(Place, On(drop.Holder.Bounds));
            if (Lines(drop.Holder) is { } line)
            {
                DrawLine(line, UIPlacement.IndexAt(line, [], ToLayout(drop.At)), []);
            }

            context.DrawText(new FormattedText(drop.Name, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 12, Brushes.White), drop.At + new Point(12, 10));
        }

        if (_into is { } into && _drag is { } drag)
        {
            context.DrawRectangle(Place, On(into.Holder.Bounds));
            foreach (var element in drag.Elements.Where(e => !UIPlacement.IsFree(e)))
            {
                context.DrawRectangle(Ghost, Outline, On(drag.Now[element]));
            }

            if (Lines(into.Holder) is { } line)
            {
                DrawLine(line, into.Index, drag.Elements);
            }
        }

        void DrawLine(UIElement parent, int index, IReadOnlyCollection<UIElement> moved)
        {
            if (UIPlacement.DropLine(parent, moved, index) is var (from, to))
            {
                context.DrawLine(Place, new Point(image.X + (from.X * scale), image.Y + (from.Y * scale)), new Point(image.X + (to.X * scale), image.Y + (to.Y * scale)));
            }
        }

        if (_guides.X is { } gx)
        {
            context.DrawLine(Guide, new Point(image.X + (gx * scale), image.Y), new Point(image.X + (gx * scale), image.Bottom));
        }

        if (_guides.Y is { } gy)
        {
            context.DrawLine(Guide, new Point(image.X, image.Y + (gy * scale)), new Point(image.Right, image.Y + (gy * scale)));
        }
    }

    /// <summary>From near the pixels of the picture have lines between them, and how near it is stands in the corner.</summary>
    private void DrawPixels(DrawingContext context)
    {
        if (_zoom.IsFit)
        {
            return;
        }

        var (rect, scale) = Fit();
        if (scale > GridFrom)
        {
            var seen = rect.Intersect(new Rect(Bounds.Size));
            for (var x = rect.X + (Math.Ceiling((seen.X - rect.X) / scale) * scale); x <= seen.Right; x += scale)
            {
                context.DrawLine(PixelLine, new Point(x, seen.Y), new Point(x, seen.Bottom));
            }

            for (var y = rect.Y + (Math.Ceiling((seen.Y - rect.Y) / scale) * scale); y <= seen.Bottom; y += scale)
            {
                context.DrawLine(PixelLine, new Point(seen.X, y), new Point(seen.Right, y));
            }
        }

        var text = new FormattedText($"{scale * 100:0}%   0: all of it", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 11, Brushes.White);
        var at = new Point(6, Bounds.Height - text.Height - 8);
        context.FillRectangle(Badge, new Rect(at.X - 4, at.Y - 2, text.Width + 8, text.Height + 4), 3);
        context.DrawText(text, at);
    }

    /// <summary>The lists an element is in, itself first.</summary>
    private static IEnumerable<UI.Widgets.ScrollView> Around(UIElement element)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            if (e is UI.Widgets.ScrollView list)
            {
                yield return list;
            }
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var at = e.GetPosition(this);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            Look(() => _zoom.By(MathF.Pow(1.2f, (float)e.Delta.Y), new EnginePoint((float)at.X, (float)at.Y), View, PictureSize));
            e.Handled = true;
        }
        else if (Document?.Selection.SelectMany(Around).FirstOrDefault(s => s.MaxOffset > 0f && s.ClipBounds.Contains(ToLayout(at))) is { } list && e.Delta != default)
        {
            list.ScrollOffset -= (float)(e.Delta.Y != 0 ? e.Delta.Y : e.Delta.X) * list.WheelStep; // only to look: where a list is scrolled is not in the layout
            Changing?.Invoke();
            InvalidateVisual();
            e.Handled = true;
        }
        else if (!_zoom.IsFit)
        {
            var by = new EnginePoint((float)(e.Delta.X * WheelStep), (float)(e.Delta.Y * WheelStep));
            Look(() => _zoom.Pan(e.KeyModifiers.HasFlag(KeyModifiers.Shift) && by.X == 0f ? new EnginePoint(by.Y, 0f) : by, PictureSize));
            e.Handled = true;
        }
        else
        {
            base.OnPointerWheelChanged(e);
        }
    }

    protected override void OnKeyUp(Avalonia.Input.KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyUp(e);
        if (e.Key == Avalonia.Input.Key.Space)
        {
            Grabs = false;
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        Grabs = false;
    }

    /// <summary>A bar at an edge of the parent that the selected element keeps its distance from, and a line to it.</summary>
    private static void HeldEdge(DrawingContext context, Point edge, Point element)
    {
        context.DrawLine(HeldPen, edge, element);
        var across = Math.Abs(edge.Y - element.Y) < 0.01 ? new Point(0, 8) : new Point(8, 0);
        context.DrawLine(Place, edge - across, edge + across);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        Focus();
        if (Document is not { } document)
        {
            return;
        }

        e.Handled = true;
        var at = e.GetPosition(this);
        var button = e.GetCurrentPoint(this).Properties;
        if (button.IsMiddleButtonPressed || (Grabs && button.IsLeftButtonPressed))
        {
            _pan = at;
            e.Pointer.Capture(this);
            return;
        }

        var point = ToLayout(at);
        var edges = button.IsRightButtonPressed ? UIEdges.None : HandleAt(at)?.Edges ?? UIEdges.None;
        if (edges == UIEdges.None)
        {
            var hit = document.ElementAt(point) ?? document.Root;
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && !button.IsRightButtonPressed)
            {
                document.Toggle(hit);
                InvalidateVisual();
                return;
            }

            if (!document.Selection.Contains(hit))
            {
                document.Selected = hit;
            }
        }

        InvalidateVisual();
        if (button.IsRightButtonPressed)
        {
            MenuAsked?.Invoke(point);
        }
        else if (button.IsLeftButtonPressed && document.Selected is { } selected && selected != document.Root)
        {
            var moving = edges != UIEdges.None ? [selected] : document.SelectedParts.OrderBy(p => p == selected ? 0 : 1).ToList(); // the first is the one that meets the others' edges
            _drag = new Drag(at, edges == UIEdges.None ? UIEdges.All : edges, [.. moving.Select(m => (m, m.Bounds))], edges == UIEdges.None ? document.HolderAt(point, moving, (float)(Rim / OnPicture().Scale), UILayoutDocument.HolderOfChild(selected)) : null);
            e.Pointer.Capture(this);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var at = e.GetPosition(this);
        if (Document is not { } document)
        {
            return;
        }

        if (_pan is { } from)
        {
            _pan = at;
            Look(() => _zoom.Pan(new EnginePoint((float)(at.X - from.X), (float)(at.Y - from.Y)), PictureSize));
            return;
        }

        if (Grabs)
        {
            return;
        }

        if (_drag is not { } drag)
        {
            var hover = document.ElementAt(ToLayout(at));
            var handle = HandleAt(at);
            Cursor = handle is { } h ? Shape(h.Cursor) : hover is not null && hover != document.Root ? Shape(StandardCursorType.SizeAll) : Cursor.Default;
            if (hover != _hover)
            {
                _hover = hover;
                InvalidateVisual();
            }

            return;
        }

        var by = at - drag.From;
        if (!drag.Started && Math.Abs(by.X) + Math.Abs(by.Y) < StartsAfter)
        {
            return;
        }

        drag.Started = true;
        var scale = OnPicture().Scale;
        drag.By = new EnginePoint((float)(by.X / scale), (float)(by.Y / scale));
        _into = drag.Edges == UIEdges.All ? Into(document, drag, ToLayout(at), (float)(Rim / scale), stay: e.KeyModifiers.HasFlag(KeyModifiers.Control)) : null;
        drag.KeepsShape = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        Move(drag, drag.By.X, drag.By.Y, e.KeyModifiers.HasFlag(KeyModifiers.Alt) || _into is not null ? 0f : (float)(Reach / scale));
        Changing?.Invoke();
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        e.Pointer.Capture(null);
        End();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        End();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = null;
        InvalidateVisual();
    }

    private void End()
    {
        _pan = null;
        if (_drag is not { } drag)
        {
            return;
        }

        var into = _into;
        (_drag, _into, _guides) = (null, null, default);
        InvalidateVisual();
        if (drag.Started)
        {
            if (into is { } place)
            {
                Document?.MoveInto(drag.Elements, place.Holder, place.Index, e => drag.Now[e]);
            }

            Changed?.Invoke();
        }
    }

    /// <summary>What the elements go into when they are let go here, and before which of its children; null when they stay with what holds them.</summary>
    /// <param name="stay">Whatever is there: they only move.</param>
    private static (UIElement Holder, int Index)? Into(UILayoutDocument document, Drag drag, EnginePoint pointer, float rim, bool stay)
    {
        var first = drag.Elements[0];
        var own = UILayoutDocument.HolderOfChild(first)!;
        var there = document.HolderAt(pointer, drag.Elements, rim, own);
        var holder = stay || there == drag.Over ? own : there;
        if (Lines(holder) is { } line)
        {
            return (holder, UIPlacement.IndexAt(line, drag.Elements, pointer));
        }

        return holder == own ? null : (holder, UILayoutDocument.EditableChildren(holder).Count);
    }

    /// <summary>What lines up the children of an element: itself, or the content of a list; null when they may be anywhere.</summary>
    private static UIElement? Lines(UIElement holder) => (holder is UI.Widgets.ScrollView scroll ? scroll.Content : holder) is { Layout: not LayoutMode.Absolute } line ? line : null;

    private void Move(Drag drag, float x, float y, float reach)
    {
        var (first, was) = drag.Moving.Find(m => UIPlacement.IsFree(m.Element));
        if (drag.Edges != UIEdges.All)
        {
            (first, was) = drag.Moving[0];
        }

        foreach (var (element, from) in drag.Moving)
        {
            drag.Now[element] = UIPlacement.Pull(from, x, y, UIEdges.All);
        }

        if (first?.Parent is not { } parent)
        {
            return; // what is in a row or a column moves when it is let go
        }

        var to = UIPlacement.Pull(was, x, y, drag.Edges);
        if (reach > 0f)
        {
            var others = UILayoutDocument.EditableChildren(parent).Where(c => c.Visible && !drag.Elements.Contains(c)).Select(c => c.Bounds).Append(parent.ContentBounds).Append(parent.Bounds);
            (to, var lineX, var lineY) = UIPlacement.Snap(to, others, reach, drag.Edges);
            _guides = (lineX, lineY);
        }
        else
        {
            _guides = default;
        }

        if (drag.Edges != UIEdges.All)
        {
            if (drag.KeepsShape || UIPlacement.KeepsShape(first))
            {
                to = UIPlacement.InShape(was, to, drag.Edges);
            }

            if (UIPlacement.IsFree(first))
            {
                UIPlacement.SetRect(first, to);
            }
            else
            {
                UIPlacement.Resize(first, to.Width, to.Height);
            }

            return;
        }

        foreach (var (element, from) in drag.Moving.Where(m => UIPlacement.IsFree(m.Element)))
        {
            var now = drag.Now[element] = new EngineRect(from.X + to.X - was.X, from.Y + to.Y - was.Y, element.Bounds.Width, element.Bounds.Height);
            UIPlacement.SetRect(element, now);
        }
    }

    /// <summary>In a row or a column only the far sides can be pulled: where it begins is its parent's business.</summary>
    private static bool Pulls(UIElement element, UIEdges edges) => UIPlacement.IsFree(element) || (edges & (UIEdges.Left | UIEdges.Top)) == 0;

    private (UIEdges Edges, StandardCursorType Cursor)? HandleAt(Point at)
    {
        if (Document is not { Selected: { } selected } document || selected == document.Root)
        {
            return null;
        }

        var (image, scale) = OnPicture();
        var b = selected.Bounds;
        foreach (var (edges, x, y, cursor) in Handles)
        {
            var middle = new Point(image.X + ((b.X + (b.Width * x)) * scale), image.Y + ((b.Y + (b.Height * y)) * scale));
            if (Pulls(selected, edges) && Near(at.X - middle.X, x, b.Width * scale) && Near(at.Y - middle.Y, y, b.Height * scale))
            {
                return (edges, cursor);
            }
        }

        return null;
    }

    /// <summary>Outwards a handle can be caught from its size away, inwards less on a small element: its middle is for moving it.</summary>
    private static bool Near(double away, double side, double length) => Math.Abs(away) <= ((side == 0 && away > 0) || (side == 1 && away < 0) ? Math.Min(Handle, length / 4) : Handle);

    private static bool IsInside(UIElement element, UIElement other)
    {
        for (var e = element.Parent; e is not null; e = e.Parent)
        {
            if (e == other)
            {
                return true;
            }
        }

        return false;
    }

    private Cursor Shape(StandardCursorType type) => _cursors.TryGetValue(type, out var cursor) ? cursor : _cursors[type] = new Cursor(type);
}
