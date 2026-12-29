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
/// <item><b>Absolute.</b> Anchor, pivot and offset.</item>
/// <item><b>Row and Column.</b> Gaps, flex-grow, justify, and cross-axis align with stretch.</item>
/// <item><b>Grid.</b> Equal columns; rows as tall as their tallest cell.</item>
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
                var columns = element.GridColumns;
                var cell = float.IsFinite(availableWidth) ? (availableWidth - (element.Gap * (columns - 1))) / columns : float.PositiveInfinity;
                float widest = 0f, height = 0f, rowHeight = 0f;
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
                        (height, rowHeight) = (height + rowHeight, 0f);
                    }
                }

                var rows = (count + columns - 1) / columns;
                return new Vector2((widest * columns) + (element.Gap * (columns - 1)), height + (element.Gap * (rows - 1)));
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

                    var outer = MeasureOuter(child, availableWidth, availableHeight);
                    var offset = new Vector2(child.Left.Resolve(availableWidth) ?? 0f, child.Top.Resolve(availableHeight) ?? 0f);
                    extent = Vector2.Max(extent, outer + Vector2.Max(offset, Vector2.Zero));
                }

                return extent;
            }
        }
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
                    var size = Size(child, Whole(child.Width, endlessWidth, content.Width), Whole(child.Height, endlessHeight, content.Height), false, false);
                    var anchor = new Vector2(content.X + (content.Width * child.Anchor.X), content.Y + (content.Height * child.Anchor.Y));
                    var offset = new Vector2(child.Left.Resolve(Whole(child.Left, endlessWidth, content.Width)) ?? 0f, child.Top.Resolve(Whole(child.Top, endlessHeight, content.Height)) ?? 0f);
                    var position = anchor + offset - new Vector2(size.X * child.Pivot.X, size.Y * child.Pivot.Y) + new Vector2(child.Margin.Left, child.Margin.Top);
                    Arrange(child, new Rect(position.X, position.Y, size.X, size.Y), element.ChildClip);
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
        var chrome = new Vector2(style.Padding.Horizontal + (2 * style.BorderWidth), style.Padding.Vertical + (2 * style.BorderWidth));
        var ownWidth = element.Width.Resolve(parentWidth);
        if (stretchWidth && element.FlexGrow > 0f && ownWidth == 0f)
        {
            ownWidth = null; // a share of a row, at the width it gets (IsShare)
        }

        var width = ownWidth ?? (stretchWidth && float.IsFinite(parentWidth) ? parentWidth - element.Margin.Horizontal : (float?)null);
        var height = element.Height.Resolve(parentHeight) ?? (stretchHeight && float.IsFinite(parentHeight) ? parentHeight - element.Margin.Vertical : (float?)null);
        // Clamped before the content is measured: wrapped text laid out at 100% and then capped by MaxWidth kept the
        // line count of the wider box and lost the lines that did not fit.
        var (leastWidth, leastHeight) = (element.LeastWidth, element.LeastHeight);
        width = width is { } w ? Math.Clamp(w, leastWidth, Math.Max(leastWidth, element.MaxWidth)) : null;
        height = height is { } h ? Math.Clamp(h, leastHeight, Math.Max(leastHeight, element.MaxHeight)) : null;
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

    /// <summary>Gives an element its border box, computes content and clip boxes, then arranges its children.</summary>
    internal static void Arrange(UIElement element, Rect bounds, Rect parentClip)
    {
        var style = element.ResolveStyle();
        element.Bounds = bounds;
        var inset = style.BorderWidth;
        element.ContentBounds = new Rect(
            bounds.X + inset + style.Padding.Left,
            bounds.Y + inset + style.Padding.Top,
            Math.Max(0f, bounds.Width - (2 * inset) - style.Padding.Horizontal),
            Math.Max(0f, bounds.Height - (2 * inset) - style.Padding.Vertical));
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
        var grow = 0f;
        for (var i = 0; i < n; i++)
        {
            var c = children[i];
            stretch[i] = (c.AlignSelf ?? element.AlignItems) == Align.Stretch && (row ? c.Height : c.Width).IsAuto;
            sizes[i] = measured[i] = Size(c, Whole(c.Width, endlessWidth, content.Width), Whole(c.Height, endlessHeight, content.Height), !row && stretch[i], row && stretch[i]);
            used += Main(sizes[i]) + (row ? c.Margin.Horizontal : c.Margin.Vertical);
            grow += c.FlexGrow;
        }

        var free = mainSize - used;
        if (free > 0 && grow > 0)
        {
            for (var i = 0; i < children.Count; i++)
            {
                if (children[i].FlexGrow > 0)
                {
                    var extra = free * children[i].FlexGrow / grow;
                    var (least, most) = row ? (children[i].LeastWidth, children[i].MaxWidth) : (children[i].LeastHeight, children[i].MaxHeight);
                    var main = Math.Clamp(Main(sizes[i]) + extra, least, Math.Max(least, most));
                    sizes[i] = row ? new Vector2(main, sizes[i].Y) : new Vector2(sizes[i].X, main);
                }
            }

            free = 0;
        }
        else if (free < 0 && grow > 0)
        {
            // Too little room: flexible children give space back, down to their minimum (grow implies shrink).
            var deficit = -free;
            for (var i = 0; i < children.Count && deficit > 0; i++)
            {
                if (children[i].FlexGrow > 0)
                {
                    var min = row ? children[i].LeastWidth : children[i].LeastHeight;
                    var take = Math.Min(Main(sizes[i]) - min, -free * children[i].FlexGrow / grow);
                    if (take > 0)
                    {
                        var main = Main(sizes[i]) - take;
                        sizes[i] = row ? new Vector2(main, sizes[i].Y) : new Vector2(sizes[i].X, main);
                        deficit -= take;
                    }
                }
            }

            free = -deficit;
        }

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
            _ => 0f,
        };
        var spacing = element.Justify == Justify.SpaceBetween && children.Count > 1 ? Math.Max(0, free) / (children.Count - 1) : 0f;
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
        var columns = element.GridColumns;
        var cellWidth = (content.Width - (element.Gap * (columns - 1))) / columns;
        var y = content.Y;
        var endlessHeight = element.EndlessHeight;
        Span<Vector2> sizes = columns <= 64 ? stackalloc Vector2[columns] : new Vector2[columns];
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

            for (var i = 0; i < inRow; i++)
            {
                var child = children[start + i];
                var x = content.X + (i * (cellWidth + element.Gap)) + child.Margin.Left;
                Arrange(child, new Rect(x, y + child.Margin.Top, sizes[i].X, sizes[i].Y), element.ChildClip);
            }

            y += rowHeight + element.Gap;
        }
    }
}
