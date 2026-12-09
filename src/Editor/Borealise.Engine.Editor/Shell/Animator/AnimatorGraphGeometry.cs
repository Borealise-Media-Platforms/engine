// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Avalonia;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Animator;

/// <summary>Where a transition's arrow goes and whether a point is on it (graph coordinates panned to the control).</summary>
internal static class AnimatorGraphGeometry
{
    /// <summary>
    /// The arrow between two node centres, moved aside when the opposite transition exists so the pair shows side by
    /// side; a transition to its own state is a loop above the node (Start is its centre). Null when a state is missing.
    /// </summary>
    public static (Point Start, Point End)? Segment(AnimatorControllerDocument document, AnimatorGraphTransition transition, Point pan)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(transition);
        var from = transition.From is null ? document.AnyStatePosition : document.FindState(transition.From)?.Position;
        if (from is not { } a || document.FindState(transition.To)?.Position is not { } b)
        {
            return null;
        }

        var half = new Point(AnimatorGraph.NodeWidth / 2, AnimatorGraph.NodeHeight / 2);
        var start = new Point(a.X, a.Y) + pan + half;
        if (transition.From == transition.To)
        {
            var top = new Point(a.X + (AnimatorGraph.NodeWidth / 2), a.Y - 10) + pan;
            return (top, top);
        }

        var end = new Point(b.X, b.Y) + pan + half;
        var direction = Normalize(end - start);
        var offset = document.Transitions.Any(o => o.From == transition.To && o.To == transition.From) ? 6 : 0;
        var side = new Point(-direction.Y * offset, direction.X * offset);
        return (start + side, end + side);
    }

    public static bool Hits((Point Start, Point End) segment, Point at, bool loop)
    {
        if (loop)
        {
            var distance = Length(at - segment.Start);
            return distance is > 8 and < 16;
        }

        var ab = segment.End - segment.Start;
        var t = Math.Clamp(Dot(at - segment.Start, ab) / Math.Max(1e-4, Dot(ab, ab)), 0, 1);
        return Length(at - (segment.Start + (ab * t))) < 6;
    }

    public static void DrawArrow(DrawingContext context, (Point Start, Point End) segment, IBrush brush, bool loop)
    {
        ArgumentNullException.ThrowIfNull(context);
        var pen = new Pen(brush, 2);
        if (loop)
        {
            context.DrawEllipse(null, pen, segment.Start, 12, 12);
            return;
        }

        context.DrawLine(pen, segment.Start, segment.End);
        var direction = Normalize(segment.End - segment.Start);
        var normal = new Point(-direction.Y, direction.X);
        var middle = (segment.Start + segment.End) / 2;
        var head = new StreamGeometry();
        using (var g = head.Open())
        {
            g.BeginFigure(middle + (direction * 8), true);
            g.LineTo(middle - (direction * 6) + (normal * 6));
            g.LineTo(middle - (direction * 6) - (normal * 6));
            g.EndFigure(true);
        }

        context.DrawGeometry(brush, null, head);
    }

    private static Point Normalize(Point v) => Length(v) is var length && length > 1e-6 ? v / length : new Point(1, 0);

    private static double Length(Point v) => Math.Sqrt(Dot(v, v));

    private static double Dot(Point a, Point b) => (a.X * b.X) + (a.Y * b.Y);
}
