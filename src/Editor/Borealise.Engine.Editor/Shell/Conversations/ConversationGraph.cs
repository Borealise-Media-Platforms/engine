// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using EngineVector2 = Borealise.Engine.Mathematics.Vector2;

namespace Borealise.Engine.Editor.Shell.Conversations;

/// <summary>
/// A conversation as boxes that lead to each other: each part with the first thing that is said in it, an arrow for every answer. Click
/// selects, drag moves, the dot on a box's right edge drags a new answer to another box or to an empty place, which makes a new part.
/// Middle-drag or Alt+drag pans, right-click adds and deletes, Delete deletes.
/// </summary>
internal sealed class ConversationGraph : Control
{
    private const double BoxWidth = 210, BoxHeight = 64, Dot = 6;
    private static readonly IBrush Ground = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x21, 0x24, 0x29));
    private static readonly Pen GridPen = new(new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x2B, 0x2E, 0x33)), 1);
    private static readonly IBrush Fill = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x33, 0x36, 0x3D));
    private static readonly IBrush Edge = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x4A, 0x50, 0x5C));
    private static readonly IBrush Top = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0xD9, 0x80, 0x26));
    private static readonly IBrush ArrowBrush = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x9A, 0xA2, 0xB1));
    private Point _pan = new(20, 20), _mouse;
    private Point? _last;
    private bool _moves, _pans;
    private ConversationPart? _leadsFrom;

    public ConversationGraph() => (Focusable, ClipToBounds) = (true, true);

    public ConversationDocument? Document { get; set; }

    public ConversationPart? Selected { get; private set; }

    /// <summary>The part the try-out is in.</summary>
    public ConversationPart? Talking { get; set; }

    public Action? SelectionChanged { get; set; }

    /// <summary>After an edit is over; true when only a box was moved.</summary>
    public Action<bool>? Edited { get; set; }

    public void Select(ConversationPart? part)
    {
        if (Selected != part)
        {
            Selected = part;
            SelectionChanged?.Invoke();
        }

        InvalidateVisual();
    }

    public void Frame()
    {
        if (Document is { } document)
        {
            _pan = new Point(24 - document.Parts.Min(p => p.Position.X), 24 - document.Parts.Min(p => p.Position.Y));
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var size = Bounds.Size;
        context.FillRectangle(Ground, new Rect(size));
        for (var x = _pan.X % 32; x < size.Width; x += 32)
        {
            context.DrawLine(GridPen, new Point(x, 0), new Point(x, size.Height));
        }

        for (var y = _pan.Y % 32; y < size.Height; y += 32)
        {
            context.DrawLine(GridPen, new Point(0, y), new Point(size.Width, y));
        }

        if (Document is not { } document)
        {
            return;
        }

        foreach (var part in document.Parts)
        {
            var from = Box(part);
            foreach (var (to, _) in part.Leads.Where(l => document.Find(l.To) is not null).DistinctBy(l => l.To))
            {
                Arrow(context, new Point(from.Right, from.Center.Y), Box(document.Find(to)!), part == Selected ? Brushes.White : ArrowBrush);
            }
        }

        foreach (var part in document.Parts)
        {
            Draw(context, part);
        }

        if (_leadsFrom is { } begin)
        {
            context.DrawLine(new Pen(ShellTheme.Accent, 2), new Point(Box(begin).Right, Box(begin).Center.Y), _mouse);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        Focus();
        if (Document is not { } document)
        {
            return;
        }

        var (at, buttons) = (e.GetPosition(this), e.GetCurrentPoint(this).Properties);
        _last = _mouse = at;
        if (buttons.IsMiddleButtonPressed || (buttons.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Alt)))
        {
            _pans = true;
        }
        else if (buttons.IsLeftButtonPressed && document.Parts.FindLast(p => Near(DotOf(p), at)) is { } from)
        {
            Select(from);
            _leadsFrom = from;
        }
        else
        {
            var part = document.Parts.FindLast(p => Box(p).Contains(at));
            Select(part);
            _moves = part is not null && buttons.IsLeftButtonPressed;
            if (buttons.IsRightButtonPressed)
            {
                Menu(document, part, at).Open(this);
                return;
            }
        }

        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        _mouse = e.GetPosition(this);
        if (_last is not { } last)
        {
            return;
        }

        var by = _mouse - last;
        if (_pans)
        {
            _pan += by;
        }
        else if (_moves && Selected is { } part)
        {
            part.Position += new EngineVector2((float)by.X, (float)by.Y);
        }

        _last = _mouse;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerReleased(e);
        var (moved, from) = (_moves, _leadsFrom);
        (_last, _moves, _pans, _leadsFrom) = (null, false, false, null);
        if (from is not null && Document is { } document && !Near(DotOf(from), _mouse))
        {
            var to = document.Parts.FindLast(p => Box(p).Contains(_mouse));
            if (to is null)
            {
                to = document.Add(Place(new Point(_mouse.X, _mouse.Y - (BoxHeight / 2))));
            }

            if (to.Name.Length > 0)
            {
                ConversationDocument.Lead(from, to.Name);
            }

            Edited?.Invoke(false);
            Select(to);
        }
        else if (moved)
        {
            Edited?.Invoke(true);
        }

        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        if (e.Key == Avalonia.Input.Key.Delete)
        {
            Delete();
            e.Handled = true;
        }
    }

    private void Delete()
    {
        if (Document is { } document && Selected is { Name.Length: > 0 } part)
        {
            document.Remove(part);
            Select(null);
            Edited?.Invoke(false);
        }
    }

    private ContextMenu Menu(ConversationDocument document, ConversationPart? part, Point at)
    {
        var menu = new ContextMenu();
        void Item(string header, Action click)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
        }

        if (part is null)
        {
            Item("New part here", () =>
            {
                Select(document.Add(Place(at)));
                Edited?.Invoke(false);
            });
            Item("Arrange all", () =>
            {
                document.Arrange();
                Frame();
                Edited?.Invoke(true);
            });
        }
        else
        {
            Item("Ends here", () =>
            {
                ConversationDocument.Lead(part, "end", "");
                Edited?.Invoke(false);
            });
            if (part.Name.Length > 0)
            {
                Item("Delete", Delete);
            }
        }

        return menu;
    }

    private void Draw(DrawingContext context, ConversationPart part)
    {
        var box = Box(part);
        var edge = part == Selected ? Brushes.White : part == Talking ? ShellTheme.Success : part.Name.Length == 0 ? Top : Edge;
        context.DrawRectangle(Fill, new Pen(edge, part == Selected || part == Talking ? 3 : 2), box, 6, 6);
        using (context.PushClip(box.Deflate(8)))
        {
            context.DrawText(Text(part.Name.Length == 0 ? "Beginning" : part.Name, ShellTheme.Text, 13, FontWeight.SemiBold), box.TopLeft + new Point(10, 7));
            var says = Text(part.Says.Length == 0 ? "(nobody says anything)" : part.Says, ShellTheme.Muted, 11, FontWeight.Normal);
            (says.MaxTextWidth, says.MaxLineCount, says.Trimming) = (BoxWidth - 24, 2, TextTrimming.CharacterEllipsis);
            context.DrawText(says, box.TopLeft + new Point(10, 27));
        }

        context.DrawEllipse(ShellTheme.Accent, null, DotOf(part), Dot, Dot);
    }

    private static void Arrow(DrawingContext context, Point from, Rect to, IBrush brush)
    {
        var end = new Point(to.Left - 2, to.Center.Y);
        var bend = Math.Max(40, Math.Abs(end.X - from.X) / 2);
        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            g.BeginFigure(from, false);
            g.CubicBezierTo(from + new Point(bend, 0), end - new Point(bend, 0), end);
            g.EndFigure(false);
        }

        context.DrawGeometry(null, new Pen(brush, 2), line);
        var head = new StreamGeometry();
        using (var g = head.Open())
        {
            g.BeginFigure(end, true);
            g.LineTo(end - new Point(10, 5));
            g.LineTo(end - new Point(10, -5));
            g.EndFigure(true);
        }

        context.DrawGeometry(brush, null, head);
    }

    private Rect Box(ConversationPart part) => new(part.Position.X + _pan.X, part.Position.Y + _pan.Y, BoxWidth, BoxHeight);

    private Point DotOf(ConversationPart part) => new(Box(part).Right, Box(part).Center.Y);

    private EngineVector2 Place(Point at) => new((float)(at.X - _pan.X), (float)(at.Y - _pan.Y));

    private static bool Near(Point one, Point other) => Math.Abs(one.X - other.X) <= Dot + 4 && Math.Abs(one.Y - other.Y) <= Dot + 4;

    private static FormattedText Text(string text, IBrush brush, double size, FontWeight weight) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Typeface.Default.FontFamily, weight: weight), size, brush);
}
