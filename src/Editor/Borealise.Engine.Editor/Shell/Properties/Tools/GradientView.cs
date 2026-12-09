// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Borealise.Engine.Particles;
using EngineColor = Borealise.Engine.Mathematics.Color;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>
/// A particle gradient as a bar over the particle's life, with its color keys below and alpha keys above: drag a key
/// to move it, double-click the bar to add a color key, right-click a key to remove it (one of each kind stays). The
/// selected color key's color and the selected alpha key's alpha are edited beside the bar (<see cref="Selected"/>).
/// </summary>
internal sealed class GradientView : Control
{
    private const double Bar = 18;
    private const double Marker = 6;
    private readonly ParticleGradient _gradient;
    private readonly Action _changed;
    private (bool Alpha, int Index) _dragging = (false, -1);

    public GradientView(ParticleGradient gradient, Action changed) =>
        (_gradient, _changed, Height, Margin) = (gradient, changed, Bar + (Marker * 2) + 4, new Thickness(0, 2));

    /// <summary>The key last clicked: alpha or color, and its index.</summary>
    public (bool Alpha, int Index) Selected { get; private set; } = (false, 0);

    public event Action? SelectionChanged;

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var width = Bounds.Width;
        var top = Marker + 2;
        const int Steps = 48;
        for (var i = 0; i < Steps; i++)
        {
            var c = _gradient.Evaluate((i + 0.5f) / Steps);
            context.FillRectangle(new SolidColorBrush(ToAvalonia(c)), new Rect(i * width / Steps, top, (width / Steps) + 1, Bar));
        }

        context.DrawRectangle(new Pen(ShellTheme.Line, 1), new Rect(0, top, width, Bar));
        for (var i = 0; i < _gradient.AlphaKeys.Count; i++)
        {
            var x = _gradient.AlphaKeys[i].Time * width;
            context.DrawEllipse(Selected == (true, i) ? ShellTheme.Warning : ShellTheme.Text, null, new Point(x, Marker / 2), Marker / 2, Marker / 2);
        }

        for (var i = 0; i < _gradient.ColorKeys.Count; i++)
        {
            var x = _gradient.ColorKeys[i].Time * width;
            var brush = new SolidColorBrush(ToAvalonia(_gradient.ColorKeys[i].Color with { A = 1f }));
            context.DrawRectangle(brush, new Pen(Selected == (false, i) ? ShellTheme.Warning : ShellTheme.Text, 1.5), new Rect(x - (Marker / 2), top + Bar + 1, Marker, Marker));
        }
    }

    public static Avalonia.Media.Color ToAvalonia(EngineColor c) =>
        Avalonia.Media.Color.FromArgb((byte)Math.Round(Math.Clamp(c.A, 0, 1) * 255), (byte)Math.Round(Math.Clamp(c.R, 0, 1) * 255), (byte)Math.Round(Math.Clamp(c.G, 0, 1) * 255), (byte)Math.Round(Math.Clamp(c.B, 0, 1) * 255));

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        var at = e.GetPosition(this);
        var hit = KeyAt(at);
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
        {
            if (hit is { } remove && (remove.Alpha ? _gradient.AlphaKeys.Count : _gradient.ColorKeys.Count) > 1)
            {
                if (remove.Alpha)
                {
                    _gradient.AlphaKeys.RemoveAt(remove.Index);
                }
                else
                {
                    _gradient.ColorKeys.RemoveAt(remove.Index);
                }

                Select((remove.Alpha, 0));
                Changed();
            }

            return;
        }

        if (hit is null && e.ClickCount == 2)
        {
            var time = Time(at);
            _gradient.ColorKeys.Add(new GradientColorKey(time, _gradient.Evaluate(time) with { A = 1f }));
            _gradient.ColorKeys.Sort((a, b) => a.Time.CompareTo(b.Time));
            Select((false, _gradient.ColorKeys.FindIndex(k => k.Time == time)));
            Changed();
            return;
        }

        if (hit is { } key)
        {
            Select(key);
            _dragging = key;
            e.Pointer.Capture(this);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        if (_dragging.Index < 0)
        {
            return;
        }

        var time = Time(e.GetPosition(this));
        if (_dragging.Alpha)
        {
            _gradient.AlphaKeys[_dragging.Index] = _gradient.AlphaKeys[_dragging.Index] with { Time = time };
        }
        else
        {
            _gradient.ColorKeys[_dragging.Index] = _gradient.ColorKeys[_dragging.Index] with { Time = time };
        }

        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging.Index >= 0)
        {
            _dragging = (false, -1);
            Changed();
        }
    }

    private void Select((bool Alpha, int Index) key)
    {
        Selected = key;
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    private void Changed()
    {
        InvalidateVisual();
        _changed();
    }

    private (bool Alpha, int Index)? KeyAt(Point at)
    {
        var alpha = at.Y < Marker + 2;
        var count = alpha ? _gradient.AlphaKeys.Count : _gradient.ColorKeys.Count;
        for (var i = 0; i < count; i++)
        {
            var x = (alpha ? _gradient.AlphaKeys[i].Time : _gradient.ColorKeys[i].Time) * Bounds.Width;
            if (Math.Abs(x - at.X) <= Marker && (alpha || at.Y > Marker + 2 + Bar))
            {
                return (alpha, i);
            }
        }

        return null;
    }

    private float Time(Point p) => (float)Math.Clamp(p.X / Math.Max(1, Bounds.Width), 0, 1);
}
