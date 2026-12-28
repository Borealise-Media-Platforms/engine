// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Borealise.Engine.Editor.Services;
using EngineVector2 = Borealise.Engine.Mathematics.Vector2;

namespace Borealise.Engine.Editor.Shell.Sprites;

/// <summary>A frame of a sprite animation as large as there is room, held at its pivot as in the game, which a drag moves.</summary>
internal sealed class SpritePreview : Control
{
    private static readonly IBrush Behind = new SolidColorBrush(Color.FromRgb(0x2A, 0x2C, 0x32));
    private static readonly IPen CrossPen = new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x30)), 1.5);
    private static readonly IPen FramePen = new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), 1);
    private static readonly EngineVector2 Middle = new(0.5f, 0.5f);
    private Rect? _still; // the picture stays while its pivot is dragged over it

    public SpritePreview()
    {
        (Focusable, ClipToBounds, Height) = (true, true, 220);
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    }

    public SpriteAnimationDocument? Document { get; set; }

    public Bitmap? Sheet { get; set; }

    public int Frame { get; set; }

    /// <summary>The frame seen through the one that is shown.</summary>
    public int? Onion { get; set; }

    /// <summary>The pivot of the frame that is shown is dragged there.</summary>
    public Action<EngineVector2>? PivotMoved { get; init; }

    private EngineVector2 PivotOf(int frame) => Document!.Frames[frame].Pivot ?? Document.Pivot ?? Middle;

    private Rect Place(int frame)
    {
        var cell = (Document!.Sheet.CellWidth, Document.Sheet.CellHeight);
        var scale = Math.Min((Bounds.Width - 24) / cell.CellWidth, (Bounds.Height - 24) / cell.CellHeight);
        scale = scale >= 1 ? Math.Floor(scale) : Math.Max(0.05, scale);
        var (size, usual, pivot) = (new Size(cell.CellWidth * scale, cell.CellHeight * scale), Document.Pivot ?? Middle, PivotOf(frame));

        // A frame with the usual pivot is in the middle; one with its own is moved, as the game would show it.
        var held = new Point((Bounds.Width / 2) + ((usual.X - 0.5) * size.Width), (Bounds.Height / 2) - ((usual.Y - 0.5) * size.Height));
        return new Rect(new Point(held.X - (pivot.X * size.Width), held.Y - ((1 - pivot.Y) * size.Height)), size);
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.FillRectangle(Behind, new Rect(Bounds.Size));
        if (Document is not { } document || Sheet is not { } sheet || Frame < 0 || Frame >= document.Frames.Count)
        {
            return;
        }

        void Picture(int frame, Rect at)
        {
            var cell = document.Sheet.Cell(document.Frames[frame].Cell);
            context.DrawImage(sheet, new Rect(cell.X, cell.Y, cell.Width, cell.Height), at);
        }

        var place = _still ?? Place(Frame);
        if (Onion is { } other && other != Frame && other >= 0 && other < document.Frames.Count)
        {
            using (context.PushOpacity(0.35))
            {
                Picture(other, Place(other));
            }
        }

        using (context.PushOpacity(Onion is null ? 1 : 0.85))
        {
            Picture(Frame, place);
        }

        context.DrawRectangle(FramePen, place);
        var pivot = PivotOf(Frame);
        var at = new Point(place.X + (pivot.X * place.Width), place.Bottom - (pivot.Y * place.Height));
        context.DrawLine(CrossPen, at - new Point(7, 0), at + new Point(7, 0));
        context.DrawLine(CrossPen, at - new Point(0, 7), at + new Point(0, 7));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        Focus();
        if (Document is { } document && Sheet is not null && Frame >= 0 && Frame < document.Frames.Count && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _still = Place(Frame);
            e.Pointer.Capture(this);
            Move(e.GetPosition(this));
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        if (_still is not null)
        {
            Move(e.GetPosition(this));
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _still = null;
        InvalidateVisual();
    }

    /// <summary>To the nearest half of a texel: between two of them, or in the middle of one.</summary>
    private void Move(Point at)
    {
        if (_still is not { } place || Document is not { } document)
        {
            return;
        }

        static float Snap(double part, int texels) => (float)(Math.Round(part * texels * 2) / (texels * 2));
        PivotMoved?.Invoke(new EngineVector2(Snap((at.X - place.X) / place.Width, document.Sheet.CellWidth), Snap((place.Bottom - at.Y) / place.Height, document.Sheet.CellHeight)));
        InvalidateVisual();
    }
}
