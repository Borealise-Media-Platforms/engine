// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using Color = Borealise.Engine.Mathematics.Color;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// The picker a color's swatch opens: a field of saturation and brightness, a strip of hues, one of opacity, and the scene's
/// usual few colors. A drag shows in the scene while it goes and is one undo step.
/// </summary>
internal sealed class ColorPicker : StackPanel
{
    private const double Side = 200, Strip = 16;

    private readonly Action<Color> _set;
    private readonly Border _hue = new() { Width = Side, Height = Side };
    private readonly Border _clear = new() { Width = Side, Height = Strip };
    private readonly Border _fieldMark = new() { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), BorderBrush = Brushes.White, BorderThickness = new Thickness(2), IsHitTestVisible = false };
    private readonly Border _hueMark = Mark(), _alphaMark = Mark();
    private Hsv _now;
    private float _alpha = 1f;

    /// <param name="more">Colors offered over the usual ones, such as a theme's, with their names.</param>
    public ColorPicker(Action<Color> set, IReadOnlyList<(string Name, Color Color)>? more = null)
    {
        _set = set;
        (Width, Spacing) = (Side, 6);
        var field = new Canvas { Width = Side, Height = Side, ClipToBounds = true, Cursor = new Cursor(StandardCursorType.Cross) };
        field.Children.AddRange([
            _hue,
            new Border { Width = Side, Height = Side, Background = Fade(Colors.White, Avalonia.Media.Color.FromArgb(0, 255, 255, 255), down: false) },
            new Border { Width = Side, Height = Side, Background = Fade(Avalonia.Media.Color.FromArgb(0, 0, 0, 0), Colors.Black, down: true) },
            _fieldMark,
        ]);
        var hues = new LinearGradientBrush { StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative) };
        for (var i = 0; i <= 6; i++)
        {
            hues.GradientStops.Add(new GradientStop(Paint(new Hsv(i / 6f, 1f, 1f).ToColor()), i / 6d));
        }

        var hue = new Canvas { Width = Side, Height = Strip, Background = hues };
        hue.Children.Add(_hueMark);
        var alpha = new Canvas { Width = Side, Height = Strip, Background = ShellTheme.ChromeDark };
        alpha.Children.AddRange([_clear, _alphaMark]);
        Drag(field, (x, y) => _now = _now with { Saturation = x, Value = 1f - y });
        Drag(hue, (x, _) => _now = _now with { Hue = MathF.Min(x, 0.9999f) });
        Drag(alpha, (x, _) => _alpha = x);
        ToolTip.SetTip(hue, "Hue");
        ToolTip.SetTip(alpha, "Opacity");
        var (own, ready) = (new WrapPanel(), new WrapPanel());
        foreach (var (name, color) in more ?? [])
        {
            Offer(own, color, name);
        }

        foreach (var hex in new[] { "#FFFFFFFF", "#9AA0A6FF", "#000000FF", "#E5484DFF", "#F5A524FF", "#F7D84BFF", "#46A758FF", "#3E9BFFFF", "#8E5CF0FF", "#7A4A24FF" })
        {
            Offer(ready, PropertyEditors.TryHex(hex)!.Value, null);
        }

        Children.AddRange([field, hue, alpha]);
        if (own.Children.Count > 0)
        {
            Children.Add(own);
        }

        Children.Add(ready);

        void Offer(WrapPanel to, Color color, string? name)
        {
            var button = new Button { Width = 18, Height = 18, MinHeight = 0, Padding = new Thickness(0), Margin = new Thickness(0, 0, 2, 0), Background = new SolidColorBrush(Paint(color)), BorderBrush = ShellTheme.Line, BorderThickness = new Thickness(1), Focusable = false };
            button.Click += (_, _) =>
            {
                Show(color);
                _set(color);
            };
            ToolTip.SetTip(button, name);
            to.Children.Add(button);
        }
    }

    /// <summary>Shows a color without setting it.</summary>
    public void Show(Color color)
    {
        (_now, _alpha) = (Hsv.From(color, _now), color.A);
        Paint();
    }

    private void Drag(Canvas on, Action<float, float> move)
    {
        void Take(PointerEventArgs e)
        {
            var at = e.GetPosition(on);
            move((float)Math.Clamp(at.X / on.Width, 0, 1), (float)Math.Clamp(at.Y / on.Height, 0, 1));
            Paint();
            _set(_now.ToColor(_alpha));
        }

        on.PointerPressed += (_, e) =>
        {
            PropertyRow.Scrubbing = true;
            e.Pointer.Capture(on);
            Take(e);
            e.Handled = true;
        };
        on.PointerMoved += (_, e) =>
        {
            if (ReferenceEquals(e.Pointer.Captured, on))
            {
                Take(e);
            }
        };
        on.PointerReleased += (_, e) => e.Pointer.Capture(null);
        on.PointerCaptureLost += (_, _) => PropertyRow.Scrubbing = false;
        on.DetachedFromVisualTree += (_, _) => PropertyRow.Scrubbing = false; // closed with the button down
    }

    private void Paint()
    {
        _hue.Background = new SolidColorBrush(Paint(new Hsv(_now.Hue, 1f, 1f).ToColor()));
        var solid = _now.ToColor();
        _clear.Background = Fade(Paint(solid.WithAlpha(0f)), Paint(solid), down: false);
        Canvas.SetLeft(_fieldMark, (_now.Saturation * Side) - 5);
        Canvas.SetTop(_fieldMark, ((1f - _now.Value) * Side) - 5);
        _fieldMark.BorderBrush = _now.Value > 0.7f && _now.Saturation < 0.4f ? Brushes.Black : Brushes.White;
        Canvas.SetLeft(_hueMark, (_now.Hue * Side) - 2);
        Canvas.SetLeft(_alphaMark, (_alpha * Side) - 2);
    }

    private static Border Mark() => new() { Width = 4, Height = Strip, BorderBrush = Brushes.Black, Background = Brushes.White, BorderThickness = new Thickness(1), IsHitTestVisible = false };

    private static LinearGradientBrush Fade(Avalonia.Media.Color from, Avalonia.Media.Color to, bool down) => new()
    {
        StartPoint = RelativePoint.TopLeft,
        EndPoint = down ? new RelativePoint(0, 1, RelativeUnit.Relative) : new RelativePoint(1, 0, RelativeUnit.Relative),
        GradientStops = { new GradientStop(from, 0), new GradientStop(to, 1) },
    };

    private static Avalonia.Media.Color Paint(Color c)
    {
        static byte Byte(float channel) => (byte)Math.Clamp(MathF.Round(channel * 255f), 0f, 255f);
        return Avalonia.Media.Color.FromArgb(Byte(c.A), Byte(c.R), Byte(c.G), Byte(c.B));
    }
}
