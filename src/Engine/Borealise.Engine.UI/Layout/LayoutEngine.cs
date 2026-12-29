// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI;

/// <summary>
/// Two-step layout, run by <see cref="UIContext"/> only when something changed:
/// <list type="number">
/// <item><b>Measure.</b> The size an element wants: fixed or percent sizes resolved against the parent, auto sizes from
/// content. Clamped to min/max and cached for the pass.</item>
/// <item><b>Arrange.</b> Each container places its children in its content box (bounds minus border and padding).</item>
/// </list>
/// Container modes:
/// <list type="bullet">
/// <item><b>Absolute.</b> Anchor, pivot and offset, or the edges an element holds.</item>
/// <item><b>Row and Column.</b> Gaps, growing and shrinking (<see cref="Distribute"/>), justify, and cross-axis align with stretch.</item>
/// <item><b>Grid.</b> Equal columns, a number of them or as many as fit; rows as tall as their tallest cell.</item>
/// <item><b>Lines.</b> With <see cref="UIElement.WrapsLines"/> a row or a column is broken into several, each laid out by itself.</item>
/// </list>
/// </summary>
public static class LayoutEngine
{
    /// <summary>Sizes measured in this pass that did not fit on their elements (<see cref="UIElement.Measured"/>).</summary>
    [ThreadStatic]
    private static Dictionary<(UIElement, float, float), Vector2>? _measureCache;

    /// <summary>Names the pass running on this thread, for the sizes kept on elements; never the same on two threads.</summary>
    [ThreadStatic]
    private static long _pass;

    private static long _passes;

    [ThreadStatic]
    private static Stack<List<UIElement>>? _childLists; // containers nest, so a few are in use at once

    /// <summary>Lays out a whole tree in <paramref name="viewport"/> (the root fills it unless sized otherwise).</summary>
    public static void Layout(UIElement root, Rect viewport)
    {
        ArgumentNullException.ThrowIfNull(root);
        ForgetSizes();
        try
        {
            var size = Size(root, viewport.Width, viewport.Height, stretchWidth: root.Width.IsAuto, stretchHeight: root.Height.IsAuto);
            Arrange(root, new Rect(viewport.X + root.Margin.Left, viewport.Y + root.Margin.Top, size.X, size.Y), viewport);
        }
        finally
        {
            ForgetSizes();
        }
    }

    private static void ForgetSizes()
    {
        _pass = Interlocked.Increment(ref _passes);
        _measureCache?.Clear();
    }

    /// <summary>Outer size (margin box) an element wants in the given parent content size.</summary>
    public static Vector2 MeasureOuter(UIElement element, float parentWidth, float parentHeight)
    {
        var size = Size(element, parentWidth, parentHeight, false, false);
        return new Vector2(size.X + element.Margin.Horizontal, size.Y + element.Margin.Vertical);
    }

    /// <summary>Content size of a container from its children and layout mode (the default <see cref="UIElement.MeasureContent"/>).</summary>
    public static Vector2 MeasureChildren(UIElement element, float availableWidth, float availableHeight)
    {
        // Loops, not LINQ: this runs for every container on every layout pass.
        var children = element.ChildList;
        var count = 0;
        foreach (var child in children)
        {
            count += child.Visible ? 1 : 0;
        }

        if (count == 0)
        {
            return Vector2.Zero;
        }

        var gaps = element.Gap * (count - 1);
        switch (element.Layout)
        {
            case LayoutMode.Row or LayoutMode.Column when element.WrapsLines && float.IsFinite(element.Layout == LayoutMode.Row ? availableWidth : availableHeight):
                return MeasureLines(element, availableWidth, availableHeight, element.Layout == LayoutMode.Row);

            case LayoutMode.Row when Shares(children, row: true):
                return MeasureShares(element, availableWidth, availableHeight, row: true);

            case LayoutMode.Column when Shares(children, row: false):
                return MeasureShares(element, availableWidth, availableHeight, row: false);

            case LayoutMode.Row:
            {
                // Growing children get the width the others leave, so wrapping text in them is as tall as it will be.
                float fixedWidth = 0f, grow = 0f, tallest = 0f;
                var shares = false;
                foreach (var child in children)
                {
                    if (!child.Visible)
                    {
                        continue;
                    }

                    if (child.FlexGrow > 0)
                    {
                        grow += child.FlexGrow;
                        shares |= IsShare(child, availableWidth);
                        continue;
                    }

                    var size = MeasureOuter(child, availableWidth, availableHeight);
                    (fixedWidth, tallest) = (fixedWidth + size.X, MathF.Max(tallest, size.Y));
                }

                var left = availableWidth - fixedWidth - gaps;
                var width = fixedWidth;
                var free = shares && float.IsFinite(left) ? left - GrowingWidth(children, availableWidth, availableHeight) : 0f;
                foreach (var child in children)
                {
                    if (child.Visible && child.FlexGrow > 0 && float.IsFinite(left) && IsShare(child, availableWidth))
                    {
                        var share = Math.Max(0f, free) * child.FlexGrow / grow;
                        width += child.LeastWidth + child.Margin.Horizontal; // it asks for no more than that
                        tallest = MathF.Max(tallest, Size(child, share + child.Margin.Horizontal, availableHeight, true, false).Y + child.Margin.Vertical);
                    }
                    else if (child.Visible && child.FlexGrow > 0)
                    {
                        var size = MeasureOuter(child, float.IsFinite(left) ? Math.Max(0f, left * child.FlexGrow / grow) : availableWidth, availableHeight);
                        (width, tallest) = (width + size.X, MathF.Max(tallest, size.Y));
                    }
                }

                return new Vector2(width + gaps, tallest);
            }

            case LayoutMode.Column:
            {
                float widest = 0f, height = 0f;
                foreach (var child in children)
                {
                    if (child.Visible)
                    {
                        var size = MeasureOuter(child, availableWidth, availableHeight);
                        (widest, height) = (MathF.Max(widest, size.X), height + size.Y);
                    }
                }

                return new Vector2(widest, height + gaps);
            }

            case LayoutMode.Grid:
            {
                var columns = GridColumns(element, availableWidth, count);
                var cell = float.IsFinite(availableWidth) ? (availableWidth - (element.Gap * (columns - 1))) / columns : element.GridCell > 0f ? element.GridCell : float.PositiveInfinity;
                float widest = 0f, height = 0f, rowHeight = 0f, highest = 0f;
                var index = 0;
                foreach (var child in children)
                {
                    if (!child.Visible)
                    {
                        continue;
                    }

                    var size = MeasureOuter(child, cell, availableHeight);
                    (widest, rowHeight) = (MathF.Max(widest, size.X), MathF.Max(rowHeight, size.Y));
                    if (++index % columns == 0 || index == count)
                    {
                        highest = MathF.Max(highest, rowHeight);
                        (height, rowHeight) = (height + rowHeight, 0f);
                    }
                }

                var rows = (count + columns - 1) / columns;
                height = element.EvenRows ? highest * rows : height;
                // Cells that share the width take all of it: only then are they as wide as they were measured.
                var width = element.GridCell <= 0f ? (widest * columns) + (element.Gap * (columns - 1)) : float.IsFinite(availableWidth) ? availableWidth : (cell * columns) + (element.Gap * (columns - 1));
                return new Vector2(width, height + (LineGap(element) * (rows - 1)));
            }

            default:
            {
                var extent = Vector2.Zero;
                foreach (var child in children)
                {
                    if (!child.Visible)
                    {
                        continue;
                    }

                    // One that holds both edges is as large as this makes it, so it asks for nothing.
                    var outer = MeasureOuter(child, availableWidth, availableHeight);
                    var offset = new Vector2(
                        (child.Right.IsAuto ? child.Left : child.Right).Resolve(availableWidth) ?? 0f, (child.Bottom.IsAuto ? child.Top : child.Bottom).Resolve(availableHeight) ?? 0f);
                    var wants = outer + Vector2.Max(offset, Vector2.Zero);
                    extent = Vector2.Max(extent, new Vector2(HoldsWidth(child) ? 0f : wants.X, HoldsHeight(child) ? 0f : wants.Y));
                }

                return extent;
            }
        }
    }

    private static float LineGap(UIElement element) => element.LineGap ?? element.Gap;

    /// <summary>How many columns a grid has at a width.</summary>
    internal static int GridColumns(UIElement element, float width, int count) =>
        element.GridCell <= 0f ? element.GridColumns : float.IsFinite(width) ? Math.Max(1, (int)MathF.Floor((width + element.Gap + 0.01f) / MathF.Max(1f, element.GridCell + element.Gap))) : Math.Max(1, count);

    /// <summary>
    /// Where the line that begins with the child <paramref name="start"/> ends (exclusive), and how high it gets. The children of the line are
    /// left in <paramref name="line"/>.
    /// </summary>
    private static (int End, Vector2 Size) TakeLine(UIElement element, List<UIElement> children, int start, float width, float height, bool row, List<UIElement> line)
    {
        line.Clear();
        var length = row ? width : height;
        var taken = 0f;
        var end = start;
        for (; end < children.Count; end++)
        {
            var child = children[end];
            var size = Size(child, width, height, false, false);
            var next = taken + (end > start ? element.Gap : 0f) + (row ? size.X + child.Margin.Horizontal : size.Y + child.Margin.Vertical);
            if (end > start && next > length + 0.01f)
            {
                break;
            }

            taken = next;
            line.Add(child);
        }

        // Shared out as it will be when it is arranged: text that got less room than it wanted has more lines.
        var n = line.Count;
        Span<Vector2> sizes = n <= 64 ? stackalloc Vector2[n] : new Vector2[n];
        var chrome = element.Gap * (n - 1);
        for (var i = 0; i < n; i++)
        {
            sizes[i] = Size(line[i], width, height, false, false);
            chrome += row ? line[i].Margin.Horizontal : line[i].Margin.Vertical;
        }

        if (row)
        {
            Distribute(line, sizes, length - chrome, row);
        }

        var cross = 0f;
        for (var i = 0; i < n; i++)
        {
            var (child, margin) = (line[i], line[i].Margin);
            cross = MathF.Max(cross, row ? Size(child, sizes[i].X + margin.Horizontal, height, true, false).Y + margin.Vertical : sizes[i].X + margin.Horizontal);
        }

        return (end, row ? new Vector2(taken, cross) : new Vector2(cross, taken));
    }

    private static Vector2 MeasureLines(UIElement element, float width, float height, bool row)
    {
        var lists = _childLists ??= new();
        var children = lists.TryPop(out var list) ? list : [];
        var line = lists.TryPop(out var other) ? other : [];
        foreach (var child in element.ChildList)
        {
            if (child.Visible)
            {
                children.Add(child);
            }
        }

        float longest = 0f, across = 0f, highest = 0f;
        var count = 0;
        for (var start = 0; start < children.Count; count++)
        {
            (start, var size) = TakeLine(element, children, start, width, height, row, line);
            var (main, cross) = row ? (size.X, size.Y) : (size.Y, size.X);
            (longest, across, highest) = (MathF.Max(longest, main), across + cross, MathF.Max(highest, cross));
        }

        across = (element.EvenRows ? highest * count : across) + (LineGap(element) * (count - 1));
        children.Clear();
        line.Clear();
        lists.Push(children);
        lists.Push(line);
        return row ? new Vector2(longest, across) : new Vector2(across, longest);
    }

    /// <summary>Places the children of a row or column that wraps: each line is laid out as a row or column of its own.</summary>
    private static void ArrangeLines(UIElement element, Rect content, List<UIElement> children, bool row)
    {
        var lists = _childLists ??= new();
        var line = lists.TryPop(out var list) ? list : [];
        var even = 0f;
        for (var start = 0; element.EvenRows && start < children.Count;)
        {
            (start, var size) = TakeLine(element, children, start, content.Width, content.Height, row, line);
            even = MathF.Max(even, row ? size.Y : size.X);
        }

        var at = row ? content.Y : content.X;
        for (var start = 0; start < children.Count;)
        {
            (start, var size) = TakeLine(element, children, start, content.Width, content.Height, row, line);
            var cross = element.EvenRows ? even : row ? size.Y : size.X;
            ArrangeFlex(element, row ? new Rect(content.X, at, content.Width, cross) : new Rect(at, content.Y, cross, content.Height), line, row);
            at += cross + LineGap(element);
        }

        line.Clear();
        lists.Push(line);
    }

    private static bool HoldsWidth(UIElement child) => !child.Left.IsAuto && !child.Right.IsAuto;

    private static bool HoldsHeight(UIElement child) => !child.Top.IsAuto && !child.Bottom.IsAuto;

    /// <summary>The room between the two edges an element holds, without its margins; null when it does not hold both, or there is no end to hold.</summary>
    private static float? Between(UIUnit start, UIUnit end, float parent, float margins) =>
        float.IsFinite(parent) && start.Resolve(parent) is { } from && end.Resolve(parent) is { } to ? Math.Max(0f, parent - from - to - margins) : null;

    /// <summary>Where an element of a size is on one axis of a parent whose children may be anywhere, without its first margin.</summary>
    private static float Place(float at, float parent, UIUnit start, UIUnit end, bool endless, float anchor, float pivot, float size, float margins)
    {
        var from = start.Resolve(Whole(start, endless, parent));
        if (end.Resolve(Whole(end, endless, parent)) is not { } to)
        {
            return at + (parent * anchor) + (from ?? 0f) - (size * pivot);
        }

        return from is { } both
            ? at + both + ((Math.Max(0f, parent - both - to - margins) - size) * pivot) // a largest or smallest size may leave some room, or too little
            : at + parent - to - margins - size;
    }

    /// <summary>Whether what a row's or column's children take can only be known by sharing out its space as <see cref="ArrangeFlex"/> does.</summary>
    private static bool Shares(List<UIElement> children, bool row)
    {
        foreach (var child in children)
        {
            if (child.Visible && (child.FlexShrink > 0f || (child.FlexGrow > 0f && (child.FlexFrom == FlexFrom.Zero || float.IsFinite(row ? child.MaxWidth : child.MaxHeight)))))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What a row or column with <see cref="Shares"/> wants: as long as its children are, equal parts all as long as the longest needs.</summary>
    private static Vector2 MeasureShares(UIElement element, float availableWidth, float availableHeight, bool row)
    {
        var lists = _childLists ??= new();
        var children = lists.TryPop(out var list) ? list : [];
        foreach (var child in element.ChildList)
        {
            if (child.Visible)
            {
                children.Add(child);
            }
        }

        var n = children.Count;
        Span<Vector2> sizes = n <= 64 ? stackalloc Vector2[n] : new Vector2[n];
        float cross = 0f, taken = element.Gap * (n - 1), length = 0f, parts = 0f, part = 0f;
        for (var i = 0; i < n; i++)
        {
            var c = children[i];
            sizes[i] = Size(c, availableWidth, availableHeight, false, false);
            var main = row ? sizes[i].X : sizes[i].Y;
            taken += row ? c.Margin.Horizontal : c.Margin.Vertical;
            if (c.FlexGrow > 0f && c.FlexFrom == FlexFrom.Zero)
            {
                (parts, part) = (parts + c.FlexGrow, MathF.Max(part, main / c.FlexGrow));
            }
            else
            {
                length += main;
            }
        }

        length += parts * part;
        var available = (row ? availableWidth : availableHeight) - taken;
        if (row)
        {
            Distribute(children, sizes, MathF.Min(length, Math.Max(0f, available)), row);
        }

        for (var i = 0; i < n; i++)
        {
            // Text that got less room than it wanted has more lines.
            var (c, margin) = (children[i], children[i].Margin);
            cross = MathF.Max(cross, row ? Size(c, sizes[i].X + margin.Horizontal, availableHeight, true, false).Y + margin.Vertical : sizes[i].X + margin.Horizontal);
        }

        children.Clear();
        lists.Push(children);
        return row ? new Vector2(length + taken, cross) : new Vector2(cross, length + taken);
    }

    /// <summary>
    /// Shares out the length of a row or column (without gaps and margins) among its children, and returns what is left, less than 0 when they
    /// do not fit. Free space goes to those that grow, by their share; what is missing comes from those that shrink or grow. One that comes to
    /// its smallest or largest size stays there, and the others share the rest.
    /// </summary>
    /// <param name="sizes">What each child wants; its length is changed to what it gets.</param>
    private static float Distribute(List<UIElement> children, Span<Vector2> sizes, float length, bool row)
    {
        static float Main(Vector2 v, bool row) => row ? v.X : v.Y;
        static float Fit(UIElement c, float main, bool row)
        {
            var (least, most) = row ? (c.LeastWidth, c.MaxWidth) : (c.LeastHeight, c.MaxHeight);
            return Math.Clamp(main, least, Math.Max(least, most));
        }

        var n = children.Count;
        Span<float> from = n <= 64 ? stackalloc float[n] : new float[n];
        Span<float> share = n <= 64 ? stackalloc float[n] : new float[n];
        var free = length;
        var shrinks = false;
        for (var i = 0; i < n; i++)
        {
            var c = children[i];
            from[i] = c.FlexGrow > 0f && c.FlexFrom == FlexFrom.Zero ? 0f : Main(sizes[i], row);
            free -= from[i] == 0f ? Fit(c, 0f, row) : from[i];
            shrinks |= c.FlexShrink > 0f;
        }

        var grows = free > 0f;
        var any = false;
        for (var i = 0; i < n; i++)
        {
            // Where one says how much it gives back, a long one gives more than a short one: else the short one would be gone first.
            var c = children[i];
            share[i] = Math.Max(0f, grows ? c.FlexGrow : !shrinks ? c.FlexGrow : (c.FlexShrink > 0f ? c.FlexShrink : c.FlexGrow) * from[i]);
            any |= share[i] > 0f;
            if (share[i] <= 0f)
            {
                Set(sizes, i, from[i] == 0f ? Fit(c, 0f, row) : from[i], row);
            }
        }

        while (any)
        {
            var (rest, all) = ((double)length, 0d);
            for (var i = 0; i < n; i++)
            {
                rest -= share[i] > 0f ? from[i] : Main(sizes[i], row);
                all += share[i];
            }

            var over = 0d; // what the limits add to, or take from, all of them together
            for (var i = 0; i < n; i++)
            {
                if (share[i] > 0f)
                {
                    var wants = from[i] + (rest * share[i] / all);
                    var gets = Fit(children[i], (float)wants, row);
                    over += gets - wants;
                    Set(sizes, i, gets, row);
                }
            }

            any = false;
            for (var i = 0; i < n && Math.Abs(over) > 0.001; i++)
            {
                if (share[i] > 0f)
                {
                    var by = Main(sizes[i], row) - (from[i] + (rest * share[i] / all));
                    if (over > 0d ? by > 0d : by < 0d)
                    {
                        (share[i], any) = (0f, true); // it stays at its limit
                    }
                }
            }

            var left = false;
            for (var i = 0; i < n; i++)
            {
                left |= share[i] > 0f;
            }

            any &= left;
        }

        for (var i = 0; i < n; i++)
        {
            length -= Main(sizes[i], row);
        }

        return MathF.Abs(length) < 0.01f ? 0f : length;

        static void Set(Span<Vector2> sizes, int i, float main, bool row) => sizes[i] = row ? new Vector2(main, sizes[i].Y) : new Vector2(sizes[i].X, main);
    }

    /// <summary>A growing child of a row with a width of 0: only the row's free space makes it as wide as it is (equal columns).</summary>
    private static bool IsShare(UIElement child, float rowWidth) => child.FlexGrow > 0f && child.Width.Resolve(rowWidth) == 0f;

    /// <summary>What the growing children of a row take before its free space is given out, as <see cref="ArrangeFlex"/> counts it.</summary>
    private static float GrowingWidth(List<UIElement> children, float availableWidth, float availableHeight)
    {
        var width = 0f;
        foreach (var child in children)
        {
            if (child.Visible && child.FlexGrow > 0)
            {
                width += (IsShare(child, availableWidth) ? child.LeastWidth : Size(child, availableWidth, availableHeight, false, false).X) + child.Margin.Horizontal;
            }
        }

        return width;
    }

    /// <summary>What a percentage of the parent is of: nothing in a list that scrolls that way (<see cref="UIElement.EndlessHeight"/>), as when it was measured.</summary>
    private static float Whole(UIUnit length, bool endless, float size) => endless && length.Kind == UIUnitKind.Percent ? float.PositiveInfinity : size;

    /// <summary>The default <see cref="UIElement.ArrangeChildren"/>: places children by the element's layout mode.</summary>
    public static void ArrangeChildren(UIElement element)
    {
        var content = element.ContentBounds;
        var lists = _childLists ??= new();
        var children = lists.TryPop(out var list) ? list : [];
        foreach (var child in element.ChildList)
        {
            if (child.Visible)
            {
                children.Add(child);
            }
        }

        switch (element.Layout)
        {
            case LayoutMode.Row or LayoutMode.Column when element.WrapsLines && !(element.Layout == LayoutMode.Row ? element.EndlessWidth : element.EndlessHeight):
                ArrangeLines(element, content, children, element.Layout == LayoutMode.Row);
                break;
            case LayoutMode.Row:
            case LayoutMode.Column:
                ArrangeFlex(element, content, children, element.Layout == LayoutMode.Row);
                break;
            case LayoutMode.Grid:
                ArrangeGrid(element, content, children);
                break;
            default:
                var (endlessWidth, endlessHeight) = (element.EndlessWidth, element.EndlessHeight);
                foreach (var child in children)
                {
                    var size = Size(
                        child, HoldsWidth(child) ? content.Width : Whole(child.Width, endlessWidth, content.Width),
                        HoldsHeight(child) ? content.Height : Whole(child.Height, endlessHeight, content.Height), false, false);
                    var x = Place(content.X, content.Width, child.Left, child.Right, endlessWidth, child.Anchor.X, child.Pivot.X, size.X, child.Margin.Horizontal);
                    var y = Place(content.Y, content.Height, child.Top, child.Bottom, endlessHeight, child.Anchor.Y, child.Pivot.Y, size.Y, child.Margin.Vertical);
                    Arrange(child, new Rect(x + child.Margin.Left, y + child.Margin.Top, size.X, size.Y), element.ChildClip);
                }

                break;
        }

        children.Clear();
        lists.Push(children);
    }

    /// <summary>Border-box size: resolved width/height, or content + padding + border when auto; stretch fills the cell.</summary>
    internal static Vector2 Size(UIElement element, float parentWidth, float parentHeight, bool stretchWidth, bool stretchHeight)
    {
        var key = new Vector2(stretchWidth ? -parentWidth - 1f : parentWidth, stretchHeight ? -parentHeight - 1f : parentHeight);
        var pass = _pass != 0 ? _pass : _pass = Interlocked.Increment(ref _passes); // measured before this thread ran any pass
        ref var measured = ref element.Measured;
        if (measured.Pass == pass)
        {
            if (measured.Count > 0 && measured.First.Key == key)
            {
                return measured.First.Size;
            }

            if (measured.Count > 1 && measured.Second.Key == key)
            {
                return measured.Second.Size;
            }

            if (measured.Count > 2 && _measureCache!.TryGetValue((element, key.X, key.Y), out var cached))
            {
                return cached;
            }
        }

        var style = element.ResolveStyle();
        var padding = Padding(element, style);
        var chrome = new Vector2(padding.Horizontal + (2 * style.BorderWidth), padding.Vertical + (2 * style.BorderWidth));
        var ownWidth = element.Width.Resolve(parentWidth);
        var ownHeight = element.Height.Resolve(parentHeight);
        if (stretchWidth && ((element.FlexGrow > 0f && (ownWidth == 0f || element.FlexFrom == FlexFrom.Zero)) || element.FlexShrink > 0f))
        {
            ownWidth = null; // a share of a row, at the width it gets (IsShare, Distribute)
        }

        if (element.Parent is { Layout: LayoutMode.Absolute })
        {
            ownWidth = Between(element.Left, element.Right, parentWidth, element.Margin.Horizontal) ?? ownWidth;
            ownHeight = Between(element.Top, element.Bottom, parentHeight, element.Margin.Vertical) ?? ownHeight;
        }

        if (element.ShapeOf is > 0f and var shape && ownWidth is null != ownHeight is null)
        {
            // One side is given: the other follows, unless the row or the column gives it a share of its own. A size given by number comes before stretching.
            if (ownWidth is null && !(stretchWidth && (element.FlexGrow > 0f || element.FlexShrink > 0f)))
            {
                ownWidth = Math.Clamp(ownHeight!.Value, element.LeastHeight, Math.Max(element.LeastHeight, element.MaxHeight)) * shape;
            }
            else if (ownHeight is null)
            {
                ownHeight = Math.Clamp(ownWidth!.Value, element.LeastWidth, Math.Max(element.LeastWidth, element.MaxWidth)) / shape;
            }
        }

        var width = ownWidth ?? (stretchWidth && float.IsFinite(parentWidth) ? parentWidth - element.Margin.Horizontal : (float?)null);
        var height = ownHeight ?? (stretchHeight && float.IsFinite(parentHeight) ? parentHeight - element.Margin.Vertical : (float?)null);
        // Clamped before the content is measured: wrapped text laid out at 100% and then capped by MaxWidth kept the
        // line count of the wider box and lost the lines that did not fit.
        var (leastWidth, leastHeight) = (element.LeastWidth, element.LeastHeight);
        width = width is { } w ? Math.Clamp(w, leastWidth, Math.Max(leastWidth, element.MaxWidth)) : null;
        height = height is { } h ? Math.Clamp(h, leastHeight, Math.Max(leastHeight, element.MaxHeight)) : null;
        if (element.ShapeOf is > 0f and var kept && (width is null || height is null))
        {
            if (width is null && height is null)
            {
                width = Math.Clamp(element.MeasureContent(MathF.Max(0f, parentWidth - element.Margin.Horizontal - chrome.X), float.PositiveInfinity).X + chrome.X, leastWidth, Math.Max(leastWidth, element.MaxWidth));
            }

            width ??= height!.Value * kept;
            height ??= width.Value / kept;
        }

        if (width is null || height is null)
        {
            var availableWidth = (width ?? (float.IsFinite(parentWidth) ? parentWidth - element.Margin.Horizontal : float.PositiveInfinity)) - chrome.X;
            var availableHeight = (height ?? (float.IsFinite(parentHeight) ? parentHeight - element.Margin.Vertical : float.PositiveInfinity)) - chrome.Y;
            var content = element.MeasureContent(Math.Max(0f, availableWidth), Math.Max(0f, availableHeight));
            width ??= content.X + chrome.X;
            height ??= content.Y + chrome.Y;
        }

        var size = new Vector2(
            Math.Clamp(width.Value, leastWidth, Math.Max(leastWidth, element.MaxWidth)),
            Math.Clamp(height.Value, leastHeight, Math.Max(leastHeight, element.MaxHeight)));
        if (measured.Pass != pass)
        {
            (measured.Pass, measured.Count) = (pass, 0);
        }

        switch (measured.Count++)
        {
            case 0:
                measured.First = (key, size);
                break;
            case 1:
                measured.Second = (key, size);
                break;
            default:
                (_measureCache ??= [])[(element, key.X, key.Y)] = size;
                break;
        }

        return size;
    }

    /// <summary>
    /// The sizes one element was measured at in one pass. Most are asked for one or two, so they live on the element;
    /// a dictionary of all of them cost more than the measuring.
    /// </summary>
    internal struct Sizes
    {
        public long Pass;
        public int Count;
        public (Vector2 Key, Vector2 Size) First;
        public (Vector2 Key, Vector2 Size) Second;
    }

    /// <summary>Its own, and on a phone the room for the camera and the corners when it keeps to the safe area.</summary>
    private static Thickness Padding(UIElement element, ResolvedStyle style) =>
        element is { KeepsToSafeArea: true, Context: { } context } && context.SafeInsets is var safe
            ? new Thickness(style.Padding.Left + safe.Left, style.Padding.Top + safe.Top, style.Padding.Right + safe.Right, style.Padding.Bottom + safe.Bottom) : style.Padding;

    /// <summary>Gives an element its border box, computes content and clip boxes, then arranges its children.</summary>
    internal static void Arrange(UIElement element, Rect bounds, Rect parentClip)
    {
        var style = element.ResolveStyle();
        element.Bounds = bounds;
        var (inset, padding) = (style.BorderWidth, Padding(element, style));
        element.ContentBounds = new Rect(
            bounds.X + inset + padding.Left,
            bounds.Y + inset + padding.Top,
            Math.Max(0f, bounds.Width - (2 * inset) - padding.Horizontal),
            Math.Max(0f, bounds.Height - (2 * inset) - padding.Vertical));
        element.PaintClip = parentClip;
        element.ClipBounds = Intersect(parentClip, bounds);
        element.ChildClip = element.Overflow == Overflow.Clip ? element.ClipBounds : parentClip;
        element.PaintRound = element.Parent is { } parent && parent.ChildClip == parentClip ? parent.ChildRound : default; // overlays get their own clip
        element.ChildRound = element.Overflow == Overflow.Clip && style.CornerRadius > 0f ? (bounds, style.CornerRadius) : element.PaintRound;
        element.ArrangeChildren();
    }

    internal static Rect Intersect(Rect a, Rect b)
    {
        var x0 = MathF.Max(a.X, b.X);
        var y0 = MathF.Max(a.Y, b.Y);
        var x1 = MathF.Min(a.X + a.Width, b.X + b.Width);
        var y1 = MathF.Min(a.Y + a.Height, b.Y + b.Height);
        return new Rect(x0, y0, MathF.Max(0f, x1 - x0), MathF.Max(0f, y1 - y0));
    }

    private static void ArrangeFlex(UIElement element, Rect content, List<UIElement> children, bool row)
    {
        float Main(Vector2 v) => row ? v.X : v.Y;
        float Cross(Vector2 v) => row ? v.Y : v.X;
        var mainSize = row ? content.Width : content.Height;
        var crossSize = row ? content.Height : content.Width;

        // Main sizes: fixed, percent or measured; free space goes to flex-grow children.
        var n = children.Count;
        Span<bool> stretch = n <= 64 ? stackalloc bool[n] : new bool[n];
        Span<Vector2> sizes = n <= 64 ? stackalloc Vector2[n] : new Vector2[n];
        Span<Vector2> measured = n <= 64 ? stackalloc Vector2[n] : new Vector2[n];
        var used = element.Gap * Math.Max(0, n - 1);
        var (endlessWidth, endlessHeight) = (element.EndlessWidth, element.EndlessHeight);
        for (var i = 0; i < n; i++)
        {
            var c = children[i];
            stretch[i] = (c.AlignSelf ?? element.AlignItems) == Align.Stretch && (row ? c.Height : c.Width).IsAuto;
            sizes[i] = measured[i] = Size(c, Whole(c.Width, endlessWidth, content.Width), Whole(c.Height, endlessHeight, content.Height), !row && stretch[i], row && stretch[i]);
            used += row ? c.Margin.Horizontal : c.Margin.Vertical;
        }

        var free = Distribute(children, sizes, mainSize - used, row);
        if (row)
        {
            // A child that grew or shrank is measured again at its width: wrapping text needs a different height.
            for (var i = 0; i < children.Count; i++)
            {
                if (MathF.Abs(sizes[i].X - measured[i].X) > 0.01f && children[i].Height.IsAuto && !stretch[i])
                {
                    sizes[i] = new Vector2(sizes[i].X, Size(children[i], sizes[i].X + children[i].Margin.Horizontal, content.Height, true, false).Y);
                }
            }
        }

        var position = element.Justify switch
        {
            Justify.Center => Math.Max(0, free) / 2f,
            Justify.End => Math.Max(0, free),
            Justify.SpaceAround => Math.Max(0, free) / n / 2f,
            Justify.SpaceEvenly => Math.Max(0, free) / (n + 1),
            _ => 0f,
        };
        var spacing = element.Justify switch
        {
            Justify.SpaceBetween when n > 1 => Math.Max(0, free) / (n - 1),
            Justify.SpaceAround => Math.Max(0, free) / n,
            Justify.SpaceEvenly => Math.Max(0, free) / (n + 1),
            _ => 0f,
        };
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            var margin = child.Margin;
            var align = child.AlignSelf ?? element.AlignItems;
            var cross = Cross(sizes[i]);
            var crossMargin = row ? margin.Vertical : margin.Horizontal;
            var crossOffset = align switch
            {
                Align.Center => (crossSize - cross - crossMargin) / 2f,
                Align.End => crossSize - cross - crossMargin,
                _ => 0f,
            };
            position += row ? margin.Left : margin.Top;
            var rect = row
                ? new Rect(content.X + position, content.Y + margin.Top + crossOffset, sizes[i].X, sizes[i].Y)
                : new Rect(content.X + margin.Left + crossOffset, content.Y + position, sizes[i].X, sizes[i].Y);
            Arrange(child, rect, element.ChildClip);
            position += Main(sizes[i]) + (row ? margin.Right : margin.Bottom) + element.Gap + spacing;
        }
    }

    private static void ArrangeGrid(UIElement element, Rect content, List<UIElement> children)
    {
        var columns = GridColumns(element, content.Width, children.Count);
        var cellWidth = (content.Width - (element.Gap * (columns - 1))) / columns;
        var y = content.Y;
        var endlessHeight = element.EndlessHeight;
        Span<Vector2> sizes = columns <= 64 ? stackalloc Vector2[columns] : new Vector2[columns];
        var even = 0f;
        for (var i = 0; element.EvenRows && i < children.Count; i++)
        {
            even = MathF.Max(even, Size(children[i], cellWidth, Whole(children[i].Height, endlessHeight, content.Height), children[i].Width.IsAuto, false).Y + children[i].Margin.Vertical);
        }

        for (var start = 0; start < children.Count; start += columns)
        {
            var inRow = Math.Min(columns, children.Count - start);
            var rowHeight = float.MinValue;
            for (var i = 0; i < inRow; i++)
            {
                var child = children[start + i];
                sizes[i] = Size(child, cellWidth, Whole(child.Height, endlessHeight, content.Height), child.Width.IsAuto, false);
                rowHeight = MathF.Max(rowHeight, sizes[i].Y + child.Margin.Vertical);
            }

            rowHeight = element.EvenRows ? even : rowHeight;
            for (var i = 0; i < inRow; i++)
            {
                var child = children[start + i];
                if (element.EvenRows)
                {
                    ArrangeInCell(element, child, new Rect(content.X + (i * (cellWidth + element.Gap)), y, cellWidth, rowHeight), sizes[i]);
                    continue;
                }

                var x = content.X + (i * (cellWidth + element.Gap)) + child.Margin.Left;
                Arrange(child, new Rect(x, y + child.Margin.Top, sizes[i].X, sizes[i].Y), element.ChildClip);
            }

            y += rowHeight + LineGap(element);
        }
    }

    /// <summary>Where a child stands in a cell that may be higher than it.</summary>
    private static void ArrangeInCell(UIElement element, UIElement child, Rect cell, Vector2 size)
    {
        var align = child.AlignSelf ?? element.AlignItems;
        var room = cell.Height - child.Margin.Vertical;
        var height = align == Align.Stretch && child.Height.IsAuto ? Math.Clamp(room, child.LeastHeight, Math.Max(child.LeastHeight, child.MaxHeight)) : size.Y;
        var down = align switch
        {
            Align.Center => (room - height) / 2f,
            Align.End => room - height,
            _ => 0f,
        };
        Arrange(child, new Rect(cell.X + child.Margin.Left, cell.Y + child.Margin.Top + down, size.X, height), element.ChildClip);
    }
}
