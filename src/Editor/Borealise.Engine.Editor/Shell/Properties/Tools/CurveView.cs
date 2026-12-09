// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Borealise.Engine.Particles;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>
/// A particle curve as a graph over the particle's life (time 0-1): drag a key to move it, double-click to add one,
/// right-click a key to remove it (two stay). The value range follows the keys, held still while dragging.
/// </summary>
internal sealed class CurveView : Control
{
    private const double KeyRadius = 4;
    private const int Samples = 64;
    private static readonly IPen Line = new Pen(new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x5A, 0xB4, 0xFF)), 1.5);
    private static readonly IPen Grid = new Pen(ShellTheme.Line, 1);
    private readonly ParticleCurve _curve;
    private readonly Action _changed;
    private int _dragging = -1;
    private (float Min, float Max) _range;

    public CurveView(ParticleCurve curve, Action changed)
    {
        (_curve, _changed, Height, Margin) = (curve, changed, 80, new Thickness(0, 2));
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    /// <summary>The value range shown: the keys' with some room, at least 1 tall.</summary>
    public static (float Min, float Max) RangeOf(IReadOnlyList<CurveKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var (min, max) = keys.Count == 0 ? (0f, 1f) : (keys.Min(k => k.Value), keys.Max(k => k.Value));
        min = Math.Min(min, 0f);
        max = Math.Max(max, min + 1f);
        var pad = (max - min) * 0.1f;
        return (min - pad, max + pad);
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var size = Bounds.Size;
        if (_dragging < 0)
        {
            _range = RangeOf(_curve.Keys);
        }

        context.FillRectangle(ShellTheme.ChromeDark, new Rect(size));
        context.DrawRectangle(Grid, new Rect(size).Deflate(0.5));
        var zero = ToScreen(0, 0).Y;
        context.DrawLine(Grid, new Point(0, zero), new Point(size.Width, zero));
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            for (var i = 0; i <= Samples; i++)
            {
                var t = i / (float)Samples;
                var p = ToScreen(t, _curve.Evaluate(t));
                if (i == 0)
                {
                    g.BeginFigure(p, false);
                }
                else
                {
                    g.LineTo(p);
                }
            }
        }

        context.DrawGeometry(null, Line, geometry);
        for (var i = 0; i < _curve.Keys.Count; i++)
        {
            var key = _curve.Keys[i];
            context.DrawEllipse(i == _dragging ? ShellTheme.Warning : ShellTheme.Text, null, ToScreen(key.Time, key.Value), KeyRadius, KeyRadius);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        var at = e.GetPosition(this);
        var key = KeyAt(at);
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
        {
            if (key >= 0 && _curve.Keys.Count > 2)
            {
                _curve.Keys.RemoveAt(key);
                Changed();
            }

            return;
        }

        if (key < 0 && e.ClickCount == 2)
        {
            var (time, _) = FromScreen(at);
            _curve.Keys.Add(new CurveKey(time, _curve.Evaluate(time)));
            _curve.Keys.Sort((a, b) => a.Time.CompareTo(b.Time));
            Changed();
            return;
        }

        _dragging = key;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        if (_dragging < 0)
        {
            return;
        }

        var (time, value) = FromScreen(e.GetPosition(this));
        var keys = _curve.Keys;
        var key = keys[_dragging];
        // Keys keep their order: one moves only between its neighbours.
        var low = _dragging > 0 ? keys[_dragging - 1].Time : 0f;
        var high = _dragging < keys.Count - 1 ? keys[_dragging + 1].Time : 1f;
        keys[_dragging] = key with { Time = Math.Clamp(time, low, high), Value = value };
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging >= 0)
        {
            _dragging = -1;
            Changed();
        }
    }

    private void Changed()
    {
        InvalidateVisual();
        _changed();
    }

    private int KeyAt(Point at)
    {
        for (var i = 0; i < _curve.Keys.Count; i++)
        {
            var p = ToScreen(_curve.Keys[i].Time, _curve.Keys[i].Value);
            if (Math.Abs(p.X - at.X) <= KeyRadius + 3 && Math.Abs(p.Y - at.Y) <= KeyRadius + 3)
            {
                return i;
            }
        }

        return -1;
    }

    private Point ToScreen(float time, float value) =>
        new(time * Bounds.Width, Bounds.Height - ((value - _range.Min) / (_range.Max - _range.Min) * Bounds.Height));

    private (float Time, float Value) FromScreen(Point p) =>
        ((float)Math.Clamp(p.X / Math.Max(1, Bounds.Width), 0, 1), _range.Min + ((float)(1 - (p.Y / Math.Max(1, Bounds.Height))) * (_range.Max - _range.Min)));
}
