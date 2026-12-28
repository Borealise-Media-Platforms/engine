// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Sprites;

/// <summary>
/// The frames of a sprite animation in order: a click chooses one, Shift and Ctrl several, and dragging puts them somewhere else. Under a
/// picture is the time it stays when it has its own, on it what it says to the game.
/// </summary>
internal sealed class FrameStrip : Control
{
    public const double Step = 72, High = 96;
    private static readonly IBrush Behind = new SolidColorBrush(Color.FromRgb(0x2A, 0x2C, 0x32));
    private static readonly IBrush Shade = new SolidColorBrush(Color.FromArgb(0xC0, 0x13, 0x14, 0x17));
    private static readonly IBrush EventBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x30));
    private static readonly IPen ChosenPen = new Pen(ShellTheme.Accent, 2);
    private static readonly IPen ShownPen = new Pen(Brushes.White, 1);
    private static readonly IPen PlacePen = new Pen(EventBrush, 3);
    private Point? _pressed;
    private int? _before;

    public FrameStrip()
    {
        (Focusable, ClipToBounds, MinHeight) = (true, true, High);
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    }

    public SpriteAnimationDocument? Document { get; set; }

    public Bitmap? Sheet { get; set; }

    public SortedSet<int> Chosen { get; } = [];

    /// <summary>The one the preview shows.</summary>
    public int Shown { get; set; }

    /// <summary>A frame was clicked.</summary>
    public Action<int>? Clicked { get; init; }

    /// <summary>The chosen ones were dropped before this one.</summary>
    public Action<int>? Dropped { get; init; }

    private int Count => Document?.Frames.Count ?? 0;

    /// <summary>Chooses one frame, or a run of them.</summary>
    public void Choose(int first, int count = 1)
    {
        Chosen.Clear();
        Chosen.UnionWith(Enumerable.Range(first, count).Where(i => i >= 0 && i < Count));
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new((Count * Step) + 24, High);

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size)); // clicks beside the frames are for the strip too
        if (Document is not { } document)
        {
            return;
        }

        for (var i = 0; i < Count; i++)
        {
            var (frame, box) = (document.Frames[i], new Rect((i * Step) + 3, 3, Step - 6, Step - 6));
            context.FillRectangle(Behind, box, 3);
            if (Sheet is { } sheet)
            {
                var cell = document.Sheet.Cell(frame.Cell);
                context.DrawImage(sheet, new Rect(cell.X, cell.Y, cell.Width, cell.Height), Fit(cell.Width, cell.Height, box.Deflate(3)));
            }

            if (frame.Event.Length > 0)
            {
                Label(context, frame.Event, box.TopLeft, EventBrush, box.Width);
            }

            Label(context, i.ToString(CultureInfo.InvariantCulture), new Point(box.X, box.Bottom - 14), ShellTheme.Muted, box.Width);
            if (frame.Seconds is { } seconds)
            {
                Label(context, $"{seconds.ToString("0.###", CultureInfo.InvariantCulture)} s", new Point(box.X, box.Bottom + 3), ShellTheme.Text, box.Width);
            }

            if (i == Shown)
            {
                context.DrawRectangle(ShownPen, box.Inflate(1), 3);
            }

            if (Chosen.Contains(i))
            {
                context.DrawRectangle(ChosenPen, box, 3);
            }
        }

        if (_before is { } place)
        {
            context.DrawLine(PlacePen, new Point((place * Step) + 1, 0), new Point((place * Step) + 1, Step));
        }
    }

    /// <summary>A picture as large as it goes into a room, in its middle.</summary>
    public static Rect Fit(double width, double height, Rect room)
    {
        var scale = Math.Min(room.Width / Math.Max(1, width), room.Height / Math.Max(1, height));
        return room.CenterRect(new Rect(0, 0, width * scale, height * scale));
    }

    private static void Label(DrawingContext context, string text, Point at, IBrush brush, double room)
    {
        var line = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 10, brush) { MaxTextWidth = room - 4, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        context.FillRectangle(Shade, new Rect(at.X, at.Y, line.Width + 4, line.Height));
        context.DrawText(line, at + new Point(2, 0));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        Focus();
        var at = e.GetPosition(this);
        var frame = (int)(at.X / Step);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (frame >= Count)
        {
            Choose(0, 0);
        }
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && Chosen.Count > 0)
        {
            var from = Shown;
            Choose(Math.Min(from, frame), Math.Abs(frame - from) + 1);
        }
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (!Chosen.Remove(frame))
            {
                Chosen.Add(frame);
            }

            Clicked?.Invoke(frame);
        }
        else
        {
            if (!Chosen.Contains(frame))
            {
                Choose(frame);
            }

            _pressed = at;
            Clicked?.Invoke(frame);
        }

        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        var at = e.GetPosition(this);
        if (_pressed is { } from && (_before is not null || Math.Abs(at.X - from.X) > 5))
        {
            _before = Math.Clamp((int)Math.Round(at.X / Step), 0, Count);
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerReleased(e);
        var (pressed, before) = (_pressed, _before);
        (_pressed, _before) = (null, null);
        if (before is { } place)
        {
            Dropped?.Invoke(place);
        }
        else if (pressed is { } at && Chosen.Count > 1)
        {
            Choose((int)(at.X / Step)); // a click on one of several, not a drag of them
        }

        InvalidateVisual();
    }
}
