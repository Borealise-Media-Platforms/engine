// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Borealise.Engine.Editor.Shell;

/// <summary>
/// An engine preview read back as pixels (the UI Editor's layout, a material's sphere), fitted to the control, with a region
/// outlined (the selected UI element). A click reports the point in the image's pixels (<see cref="Clicked"/>).
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Avalonia controls are not disposed; the bitmap is released when the control leaves the tree.")]
internal class CapturedImage : Control
{
    private static readonly IPen SelectionPen = new Pen(new SolidColorBrush(Avalonia.Media.Color.FromRgb(0xFF, 0x4D, 0xFF)), 2);
    private WriteableBitmap? _bitmap;
    private Point? _dragFrom;

    public CapturedImage() => ClipToBounds = true;

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _bitmap?.Dispose();
        _bitmap = null;
    }

    /// <summary>The selected element's bounds in layout pixels, outlined over the image.</summary>
    public Rect? Selection { get; set; }

    public event Action<Point>? Clicked;

    /// <summary>A drag with the left button, in control pixels (a model preview orbits).</summary>
    public event Action<Vector>? Dragged;

    /// <summary>The wheel turned over the image (a model preview zooms).</summary>
    public event Action<double>? Wheel;

    /// <summary>Copies a capture (RGBA rows, top first) into the image.</summary>
    public void Show(byte[] pixels, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (_bitmap is null || _bitmap.PixelSize.Width != width || _bitmap.PixelSize.Height != height)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormats.Rgba8888, AlphaFormat.Opaque);
        }

        using (var buffer = _bitmap.Lock())
        {
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(pixels, y * width * 4, buffer.Address + (y * buffer.RowBytes), width * 4);
            }
        }

        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_bitmap is null)
        {
            return;
        }

        var (rect, scale) = Fit();
        context.DrawImage(_bitmap, new Rect(_bitmap.Size), rect);
        if (Selection is { } s)
        {
            context.DrawRectangle(SelectionPen, new Rect(rect.X + (s.X * scale), rect.Y + (s.Y * scale), s.Width * scale, s.Height * scale));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        if (_bitmap is null)
        {
            return;
        }

        var (rect, scale) = Fit();
        var at = e.GetPosition(this);
        _dragFrom = at;
        e.Pointer.Capture(this);
        if (rect.Contains(at))
        {
            Clicked?.Invoke(new Point((at.X - rect.X) / scale, (at.Y - rect.Y) / scale));
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        if (_dragFrom is { } from)
        {
            var at = e.GetPosition(this);
            Dragged?.Invoke(at - from);
            _dragFrom = at;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragFrom = null;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerWheelChanged(e);
        if (Wheel is not null)
        {
            Wheel(e.Delta.Y);
            e.Handled = true;
        }
    }

    /// <summary>The image in its own pixels; null before the first capture.</summary>
    protected PixelSize? Picture => _bitmap?.PixelSize;

    /// <summary>Where the image sits (centred, aspect kept) and its scale from layout pixels.</summary>
    protected virtual (Rect Rect, double Scale) Fit()
    {
        if (_bitmap is null)
        {
            return (default, 1);
        }

        var size = _bitmap.PixelSize;
        var scale = Math.Min(Bounds.Width / size.Width, Bounds.Height / size.Height);
        var (w, h) = (size.Width * scale, size.Height * scale);
        return (new Rect((Bounds.Width - w) / 2, (Bounds.Height - h) / 2, w, h), scale);
    }
}
