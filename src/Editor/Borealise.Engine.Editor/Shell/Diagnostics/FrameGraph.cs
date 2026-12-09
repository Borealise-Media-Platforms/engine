// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Borealise.Engine.Editor.Shell.Diagnostics;

/// <summary>
/// Frame times as a line, oldest on the left, over a scale of at least 33.4 ms (30 fps) so a smooth editor reads as a
/// flat line low down; the 16.7 ms (60 fps) mark is drawn faintly.
/// </summary>
internal sealed class FrameGraph : Control
{
    private static readonly IPen Line = new Pen(ShellTheme.Accent, 1.2);
    private static readonly IPen Mark = new Pen(ShellTheme.Line, 1, DashStyle.Dash);
    private double[] _values = [];

    public FrameGraph() => Height = 60;

    public void Show(double[] milliseconds)
    {
        _values = milliseconds;
        InvalidateVisual();
    }

    /// <summary>The top of the scale: the slowest frame, at least 33.4 ms.</summary>
    public static double Scale(IReadOnlyList<double> milliseconds) => Math.Max(33.4, milliseconds.Count > 0 ? milliseconds.Max() : 0);

    public override void Render(DrawingContext context)
    {
        var (width, height) = (Bounds.Width, Bounds.Height);
        context.FillRectangle(ShellTheme.ChromeDark, new Rect(Bounds.Size));
        var scale = Scale(_values);
        var mark = height - (16.7 / scale * height);
        context.DrawLine(Mark, new Point(0, mark), new Point(width, mark));
        if (_values.Length < 2)
        {
            return;
        }

        var geometry = new StreamGeometry();
        using (var draw = geometry.Open())
        {
            for (var i = 0; i < _values.Length; i++)
            {
                var point = new Point(i * width / (_values.Length - 1), height - (_values[i] / scale * height));
                if (i == 0)
                {
                    draw.BeginFigure(point, isFilled: false);
                }
                else
                {
                    draw.LineTo(point);
                }
            }

            draw.EndFigure(isClosed: false);
        }

        context.DrawGeometry(null, Line, geometry);
    }
}
