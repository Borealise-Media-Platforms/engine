// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// Placing UI elements by hand: from where one should be on the screen to its anchor, offset and size. Rectangles are border boxes in
/// layout pixels, as <see cref="UIElement.Bounds"/> has them after the last layout. A length in percent stays one.
/// </summary>
public static class UIPlacement
{
    /// <summary>The visible elements that do not fit on a screen of a size; of one inside another only the outer. What scrolls may be longer.</summary>
    public static IReadOnlyList<UIElement> OffScreen(UIElement root, Vector2 size)
    {
        ArgumentNullException.ThrowIfNull(root);
        List<UIElement> found = [];
        void Look(UIElement element)
        {
            foreach (var child in UILayoutDocument.EditableChildren(element).Where(c => c.Visible))
            {
                var b = child.Bounds;
                if (b.Width > 0f && b.Height > 0f && (b.X < -1f || b.Y < -1f || b.X + b.Width > size.X + 1f || b.Y + b.Height > size.Y + 1f))
                {
                    found.Add(child);
                }
                else if (child is not ScrollView)
                {
                    Look(child);
                }
            }
        }

        Look(root);
        return found;
    }

    /// <summary>How far from the edge an element goes that is sent to a corner.</summary>
    public const float EdgeGap = 16f;

    /// <summary>Whether it may be anywhere: its parent does not line its children up.</summary>
    public static bool IsFree(UIElement element) => element?.Parent is { Layout: LayoutMode.Absolute };

    /// <summary>Whether it is as wide as its left and right edges leave it (<see cref="UIElement.Right"/>).</summary>
    public static bool HoldsWidth(UIElement element) => IsFree(element) && !element.Left.IsAuto && !element.Right.IsAuto;

    /// <summary>Whether it is as tall as its top and bottom edges leave it.</summary>
    public static bool HoldsHeight(UIElement element) => IsFree(element) && !element.Top.IsAuto && !element.Bottom.IsAuto;

    /// <summary>Whether an element is made to hold others; a button could, but nobody wants a label in it by accident.</summary>
    public static bool IsContainer(UIElement element) => element is Panel or ScrollView || element?.GetType() == typeof(UIElement);

    /// <summary>Moves and resizes a free element; its anchor and the edges it holds stay, so it still follows them.</summary>
    public static void SetRect(UIElement element, Rect to)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Parent is not { } parent)
        {
            return;
        }

        var (area, was, margin) = (parent.ContentBounds, element.Bounds, element.Margin);
        Resize(element, to.Width, to.Height);
        // A size that content or a limit decides is not the one asked for: the edge that was held is kept by the caller's next move.
        (element.Left, element.Right) = Along(element.Left, element.Right, to.X - area.X, to.Width, was.Width, area.Width, element.Anchor.X, element.Pivot.X, margin.Left, margin.Right);
        (element.Top, element.Bottom) = Along(element.Top, element.Bottom, to.Y - area.Y, to.Height, was.Height, area.Height, element.Anchor.Y, element.Pivot.Y, margin.Top, margin.Bottom);
        element.InvalidateLayout();
    }

    /// <summary>The distances on one axis of an element that is to be <paramref name="to"/> from its parent's first edge.</summary>
    private static (UIUnit Start, UIUnit End) Along(UIUnit start, UIUnit end, float to, float length, float was, float area, float anchor, float pivot, float before, float after)
    {
        if (end.Resolve(area) is not { } right)
        {
            return (Length(start, to - before - (area * anchor) + (length * pivot), area), end);
        }

        if (start.Resolve(area) is not { } left)
        {
            return (start, Length(end, area - to - length - after, area));
        }

        // A largest size leaves some room around it, which goes along when it is only moved.
        var spare = MathF.Abs(length - was) > 0.01f ? 0f : Math.Max(0f, area - left - right - before - after - length);
        return (Length(start, to - before - (spare * pivot), area), Length(end, area - to - length - after - (spare * (1f - pivot)), area));
    }

    /// <summary>Whether one of its sides follows the other (<see cref="UIElement.Aspect"/>).</summary>
    public static bool KeepsShape(UIElement element) =>
        element is { Aspect: > 0f } or UI.Widgets.Image { AspectOfPicture: true } && !(GivenWidth(element) && GivenHeight(element));

    /// <summary>Whether its width is a number, a part of the parent or between two edges.</summary>
    public static bool GivenWidth(UIElement element) => element is not null && (HoldsWidth(element) || !element.Width.IsAuto);

    public static bool GivenHeight(UIElement element) => element is not null && (HoldsHeight(element) || !element.Height.IsAuto);

    /// <summary>A rectangle that was pulled by some of its sides, back in the shape it had: the other sides stay where they are.</summary>
    public static Rect InShape(Rect was, Rect to, UIEdges edges)
    {
        if (edges is UIEdges.All or UIEdges.None || was.Width <= 0f || was.Height <= 0f)
        {
            return to;
        }

        var (wide, high) = (to.Width / was.Width, to.Height / was.Height);
        var sideways = (edges & (UIEdges.Left | UIEdges.Right)) != 0;
        var upright = (edges & (UIEdges.Top | UIEdges.Bottom)) != 0;
        var scale = !upright ? wide : !sideways ? high : MathF.Abs(wide - 1f) > MathF.Abs(high - 1f) ? wide : high;
        var (width, height) = (was.Width * scale, was.Height * scale);
        return new Rect(edges.HasFlag(UIEdges.Left) ? was.X + was.Width - width : was.X, edges.HasFlag(UIEdges.Top) ? was.Y + was.Height - height : was.Y, width, height);
    }

    /// <summary>Sets the sides that differ from what it has now; a side that fits its content goes on doing so until it is pulled.</summary>
    public static void Resize(UIElement element, float width, float height)
    {
        ArgumentNullException.ThrowIfNull(element);
        var area = element.Parent?.ContentBounds ?? element.Bounds;
        var (follows, byHeight) = (KeepsShape(element), GivenHeight(element));
        if (MathF.Abs(width - element.Bounds.Width) > 0.01f && !HoldsWidth(element) && !(follows && byHeight))
        {
            element.Width = Length(element.Width, MathF.Max(1f, width), area.Width);
        }

        if (MathF.Abs(height - element.Bounds.Height) > 0.01f && !HoldsHeight(element) && !(follows && !byHeight))
        {
            element.Height = Length(element.Height, MathF.Max(1f, height), area.Height);
        }

        element.InvalidateLayout();
    }

    /// <summary>
    /// Ties an element to a point of its parent, (0, 0) the top left and (1, 1) the bottom right, so it stays there on every screen.
    /// </summary>
    /// <param name="keepPlace">It stays where it is now; else it goes to that point, a little away from the edges.</param>
    public static void SetAnchor(UIElement element, Vector2 anchor, bool keepPlace)
    {
        ArgumentNullException.ThrowIfNull(element);
        var bounds = element.Bounds;
        (element.Anchor, element.Pivot) = (anchor, anchor);
        (element.Width, element.Height) = (Unstretched(element.Width, bounds.Width, HoldsWidth(element)), Unstretched(element.Height, bounds.Height, HoldsHeight(element)));
        (element.Right, element.Bottom) = (UIUnit.Auto, UIUnit.Auto);
        if (keepPlace)
        {
            (element.Left, element.Top) = (UIUnit.Pixels(0f), UIUnit.Pixels(0f));
            SetRect(element, bounds);
            return;
        }

        static float Gap(float at) => at == 0f ? EdgeGap : at == 1f ? -EdgeGap : 0f;
        (element.Left, element.Top) = (UIUnit.Pixels(Gap(anchor.X)), UIUnit.Pixels(Gap(anchor.Y)));
        element.InvalidateLayout();
    }

    /// <summary>
    /// Makes a side grow with its parent, by holding both edges: at the very edge, or, when it is there already, <see cref="EdgeGap"/> away from it.
    /// </summary>
    /// <param name="keepPlace">It stays as far from both edges as it is now.</param>
    public static void Stretch(UIElement element, bool wide, bool tall, bool keepPlace)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Parent is not { } parent)
        {
            return;
        }

        var (bounds, area) = (element.Bounds, parent.ContentBounds);
        if (wide)
        {
            (element.Anchor, element.Pivot) = (new Vector2(0f, element.Anchor.Y), new Vector2(0.5f, element.Pivot.Y)); // in the middle of the room when it has a largest width
            (element.Left, element.Right) = Edges(bounds.X - area.X - element.Margin.Left, area.X + area.Width - bounds.X - bounds.Width - element.Margin.Right, element.Left, element.Right);
            element.Width = UIUnit.Auto;
        }

        if (tall)
        {
            (element.Anchor, element.Pivot) = (new Vector2(element.Anchor.X, 0f), new Vector2(element.Pivot.X, 0.5f));
            (element.Top, element.Bottom) = Edges(bounds.Y - area.Y - element.Margin.Top, area.Y + area.Height - bounds.Y - bounds.Height - element.Margin.Bottom, element.Top, element.Bottom);
            element.Height = UIUnit.Auto;
        }

        element.InvalidateLayout();

        (UIUnit Start, UIUnit End) Edges(float start, float end, UIUnit first, UIUnit last)
        {
            var gap = first == UIUnit.Pixels(0f) && last == first ? EdgeGap : 0f;
            return keepPlace ? (UIUnit.Pixels(MathF.Round(start)), UIUnit.Pixels(MathF.Round(end))) : (UIUnit.Pixels(gap), UIUnit.Pixels(gap));
        }
    }

    /// <summary>Lets the children of a row, a column or a grid be anywhere; each stays where it is.</summary>
    public static void FreeChildren(UIElement parent)
    {
        ArgumentNullException.ThrowIfNull(parent);
        var places = parent.Children.Select(c => (Child: c, c.Bounds)).ToList();
        parent.Layout = LayoutMode.Absolute;
        foreach (var (child, bounds) in places)
        {
            (child.Anchor, child.Pivot, child.FlexGrow, child.AlignSelf) = (Vector2.Zero, Vector2.Zero, 0f, null);
            (child.Right, child.Bottom, child.FlexShrink, child.FlexFrom) = (UIUnit.Auto, UIUnit.Auto, 0f, FlexFrom.Content);
            (child.Left, child.Top, child.Width, child.Height) = (UIUnit.Pixels(0f), UIUnit.Pixels(0f), Kept(child.Width, bounds.Width), Kept(child.Height, bounds.Height));
            SetRect(child, bounds);
        }

        static UIUnit Kept(UIUnit was, float now) => was.Kind == UIUnitKind.Percent ? was : UIUnit.Pixels(MathF.Round(now)); // a stretched one was as wide as the column
    }

    /// <summary>
    /// The lines a row, a column or a grid has its children in, as they lie: one, or several when it wraps or is a grid. Each is the first child, how many, and where
    /// it begins and ends across.
    /// </summary>
    private static List<(int First, int Count, float From, float To)> LinesOf(UIElement parent, List<UIElement> children)
    {
        var column = parent.Layout == LayoutMode.Column;
        var several = parent.Layout == LayoutMode.Grid || parent.WrapsLines;
        List<(int First, int Count, float From, float To)> lines = [];
        for (var i = 0; i < children.Count; i++)
        {
            var b = children[i].Bounds;
            var (along, from, to) = column ? (b.Y, b.X, b.X + b.Width) : (b.X, b.Y, b.Y + b.Height);
            var before = i == 0 ? default : children[i - 1].Bounds;
            if (i == 0 || (several && along < (column ? before.Y + before.Height : before.X + before.Width) - 0.5f && from > lines[^1].From + 0.5f))
            {
                lines.Add((i, 1, from, to)); // it goes back to the beginning
            }
            else
            {
                lines[^1] = (lines[^1].First, lines[^1].Count + 1, MathF.Min(lines[^1].From, from), MathF.Max(lines[^1].To, to));
            }
        }

        return lines;
    }

    /// <summary>Where in a row, a column or a grid something belongs that is dropped at a point, counted among the children that do not move.</summary>
    public static int IndexAt(UIElement parent, IReadOnlyCollection<UIElement> moved, Vector2 point)
    {
        ArgumentNullException.ThrowIfNull(parent);
        var all = UILayoutDocument.EditableChildren(parent).Where(c => !moved.Contains(c)).ToList();
        var others = all.Where(c => c.Visible).ToList();
        var lines = LinesOf(parent, others);
        var column = parent.Layout == LayoutMode.Column;
        var (along, across) = column ? (point.Y, point.X) : (point.X, point.Y);
        for (var l = 0; l < lines.Count; l++)
        {
            var line = lines[l];
            if (l < lines.Count - 1 && across > (line.To + lines[l + 1].From) / 2f)
            {
                continue;
            }

            for (var i = line.First; i < line.First + line.Count; i++)
            {
                var b = others[i].Bounds;
                if (along < (column ? b.Y + (b.Height / 2f) : b.X + (b.Width / 2f)))
                {
                    return all.IndexOf(others[i]);
                }
            }

            return l < lines.Count - 1 ? all.IndexOf(others[line.First + line.Count - 1]) + 1 : all.Count;
        }

        return all.Count;
    }

    /// <summary>The line between the children of a row, a column or a grid where something dropped as the one at <paramref name="index"/> goes; null when there are no others.</summary>
    public static (Vector2 From, Vector2 To)? DropLine(UIElement parent, IReadOnlyCollection<UIElement> moved, int index)
    {
        ArgumentNullException.ThrowIfNull(parent);
        var all = UILayoutDocument.EditableChildren(parent).Where(c => !moved.Contains(c)).ToList();
        var after = all.Skip(index).FirstOrDefault(c => c.Visible)?.Bounds;
        var before = all.Take(index).LastOrDefault(c => c.Visible)?.Bounds;
        if ((after ?? before) is not { } near)
        {
            return null;
        }

        if (parent.Layout == LayoutMode.Column)
        {
            if (before is { } last && after is { } next && next.Y < last.Y + last.Height - 0.5f)
            {
                before = null; // the next one begins another line
            }

            var y = after is { } below ? before is { } above ? (above.Y + above.Height + below.Y) / 2f : below.Y - (parent.Gap / 2f) : near.Y + near.Height + (parent.Gap / 2f);
            var left = MathF.Min(after?.X ?? near.X, before?.X ?? near.X);
            return (new Vector2(left, y), new Vector2(MathF.Max((after ?? near).X + (after ?? near).Width, (before ?? near).X + (before ?? near).Width), y));
        }

        var isLine = before is { } b && after is { } a && a.X >= b.X + b.Width - 0.5f; // else the next one begins a line
        var x = after is { } right ? before is { } left2 && isLine ? (left2.X + left2.Width + right.X) / 2f : right.X - (parent.Gap / 2f) : near.X + near.Width + (parent.Gap / 2f);
        return (new Vector2(x, near.Y), new Vector2(x, near.Y + near.Height));
    }

    /// <summary>
    /// Pulls a moving rectangle's edges and middle to those of <paramref name="others"/> that are near.
    /// </summary>
    /// <param name="edges">Which of its sides move: all of them, or those that are being pulled.</param>
    /// <returns>The rectangle, and the lines it met: x of the upright one, y of the level one.</returns>
    public static (Rect Rect, float? X, float? Y) Snap(Rect moving, IEnumerable<Rect> others, float reach, UIEdges edges = UIEdges.All)
    {
        ArgumentNullException.ThrowIfNull(others);
        float bestX = reach, bestY = reach;
        float? lineX = null, lineY = null;
        float[] ownX = edges == UIEdges.All ? [moving.X, moving.X + (moving.Width / 2f), moving.X + moving.Width]
            : edges.HasFlag(UIEdges.Left) ? [moving.X] : edges.HasFlag(UIEdges.Right) ? [moving.X + moving.Width] : [];
        float[] ownY = edges == UIEdges.All ? [moving.Y, moving.Y + (moving.Height / 2f), moving.Y + moving.Height]
            : edges.HasFlag(UIEdges.Top) ? [moving.Y] : edges.HasFlag(UIEdges.Bottom) ? [moving.Y + moving.Height] : [];
        float byX = 0f, byY = 0f;
        foreach (var other in others)
        {
            foreach (var at in (ReadOnlySpan<float>)[other.X, other.X + (other.Width / 2f), other.X + other.Width])
            {
                foreach (var own in ownX)
                {
                    if (MathF.Abs(at - own) < bestX)
                    {
                        (bestX, byX, lineX) = (MathF.Abs(at - own), at - own, at);
                    }
                }
            }

            foreach (var at in (ReadOnlySpan<float>)[other.Y, other.Y + (other.Height / 2f), other.Y + other.Height])
            {
                foreach (var own in ownY)
                {
                    if (MathF.Abs(at - own) < bestY)
                    {
                        (bestY, byY, lineY) = (MathF.Abs(at - own), at - own, at);
                    }
                }
            }
        }

        return (Pull(moving, byX, byY, edges), lineX, lineY);
    }

    /// <summary>The rectangle after its <paramref name="edges"/> were pulled by so much; never smaller than a pixel.</summary>
    public static Rect Pull(Rect rect, float x, float y, UIEdges edges)
    {
        if (edges == UIEdges.All)
        {
            return new Rect(rect.X + x, rect.Y + y, rect.Width, rect.Height);
        }

        var (left, top, right, bottom) = (rect.X, rect.Y, rect.X + rect.Width, rect.Y + rect.Height);
        left = edges.HasFlag(UIEdges.Left) ? MathF.Min(left + x, right - 1f) : left;
        right = edges.HasFlag(UIEdges.Right) ? MathF.Max(right + x, left + 1f) : right;
        top = edges.HasFlag(UIEdges.Top) ? MathF.Min(top + y, bottom - 1f) : top;
        bottom = edges.HasFlag(UIEdges.Bottom) ? MathF.Max(bottom + y, top + 1f) : bottom;
        return new Rect(left, top, right - left, bottom - top);
    }

    private static UIUnit Unstretched(UIUnit was, float now, bool held) => held || was.Kind == UIUnitKind.Percent ? UIUnit.Pixels(MathF.Round(now)) : was;

    private static UIUnit Length(UIUnit was, float pixels, float of) =>
        was.Resolve(of) is { } same && MathF.Abs(same - pixels) < 0.01f ? was : was.Kind == UIUnitKind.Percent && of > 0f ? UIUnit.Percent(MathF.Round(pixels / of * 100f, 2)) : UIUnit.Pixels(MathF.Round(pixels));
}

/// <summary>The sides of a rectangle that a drag moves.</summary>
[Flags]
public enum UIEdges
{
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8,
    All = 15,
}
