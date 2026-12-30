// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI;

/// <summary>
/// Which element an arrow, the D-pad or the left stick goes to. What lies straight that way comes before what is only partly that way,
/// then the nearest. Of a list that scrolls only what is seen counts, unless the focus is in that list.
/// </summary>
internal static class FocusNavigator
{
    private const float Slack = 1f; // elements that touch may overlap by a rounding error

    public static UIElement? Next(UIElement current, IEnumerable<UIElement> candidates, Key direction)
    {
        var from = On(current);
        var sideways = direction is Key.Left or Key.Right;
        UIElement? best = null;
        var bestScore = (Aside: true, Distance: float.MaxValue);
        foreach (var element in candidates)
        {
            if (element == current || Seen(element, current) is not { } to)
            {
                continue;
            }

            // Along the way it goes, growing that way; and across it.
            var (near, far, nearFrom, farFrom) = direction switch
            {
                Key.Right => (to.X, to.X + to.Width, from.X, from.X + from.Width),
                Key.Left => (-to.X - to.Width, -to.X, -from.X - from.Width, -from.X),
                Key.Down => (to.Y, to.Y + to.Height, from.Y, from.Y + from.Height),
                _ => (-to.Y - to.Height, -to.Y, -from.Y - from.Height, -from.Y),
            };
            if (near <= nearFrom + Slack || near + far <= nearFrom + farFrom + Slack)
            {
                continue;
            }

            var gap = sideways ? Gap(from.Y, from.Height, to.Y, to.Height) : Gap(from.X, from.Width, to.X, to.Width);
            var middles = sideways ? MathF.Abs(to.Center.Y - from.Center.Y) : MathF.Abs(to.Center.X - from.Center.X);
            var score = (Aside: gap > -Slack, Distance: MathF.Max(0f, near - farFrom) + (2f * MathF.Max(0f, gap)) + (0.1f * middles));
            if (score.Aside == bestScore.Aside ? score.Distance < bestScore.Distance : bestScore.Aside)
            {
                (best, bestScore) = (element, score);
            }
        }

        return best;
    }

    /// <summary>The one nearest to where the focus was, for when its element is gone.</summary>
    public static UIElement? Nearest(Rect at, IEnumerable<UIElement> candidates) => candidates.MinBy(e => Vector2.Distance(On(e).Center, at.Center));

    /// <summary>Where it is drawn, in context coordinates.</summary>
    public static Rect On(UIElement element)
    {
        var box = element.Bounds;
        var (from, to) = (element.ToContext(new Vector2(box.X, box.Y)), element.ToContext(new Vector2(box.X + box.Width, box.Y + box.Height)));
        return new Rect(from.X, from.Y, to.X - from.X, to.Y - from.Y);
    }

    private static Rect? Seen(UIElement element, UIElement current)
    {
        var box = On(element);
        for (var e = element.Parent; e is not null; e = e.Parent)
        {
            if (e is not ScrollView || UIContext.IsSelfOrAncestor(e, current))
            {
                continue;
            }

            var view = On(e);
            var (left, top) = (MathF.Max(box.X, view.X), MathF.Max(box.Y, view.Y));
            box = new Rect(left, top, MathF.Min(box.X + box.Width, view.X + view.Width) - left, MathF.Min(box.Y + box.Height, view.Y + view.Height) - top);
            if (box.Width <= Slack || box.Height <= Slack)
            {
                return null;
            }
        }

        return box;
    }

    private static float Gap(float a, float aLength, float b, float bLength) => MathF.Max(a, b) - MathF.Min(a + aLength, b + bLength);
}
