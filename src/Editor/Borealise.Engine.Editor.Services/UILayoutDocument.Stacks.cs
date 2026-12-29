// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Editor.Services;

/// <summary>Rows, columns and grids made from what is selected and taken apart again, and moving things into and out of them.</summary>
public sealed partial class UILayoutDocument
{
    /// <summary>
    /// Puts what is selected into a new panel that lines it up as it lies there, in the place where it was. The panel is selected.
    /// </summary>
    /// <param name="mode">A row, a column, a grid, or Absolute for a panel in which everything stays where it is; null to see from the places.</param>
    /// <returns>How they were lined up; null when nothing was selected.</returns>
    public UILineUp? Group(LayoutMode? mode = null)
    {
        var parts = SelectedParts;
        if (parts.Count == 0)
        {
            return null;
        }

        var places = parts.Select(p => p.Bounds).ToList();
        var stack = UILineUp.Of(places, mode);
        var common = Above(parts[0]).First(a => parts.All(p => Above(p).Contains(a)));
        var index = IndexIn(common, parts[0].Parent == common ? parts[0] : Above(parts[0]).First(a => a.Parent == common));
        var whole = places.Aggregate(Union);
        var ordered = stack.Order.Select(i => (Element: parts[i], Place: places[i])).ToList();
        var (wide, tall) = (ordered.Select(o => Follows(o.Element, width: true)).Max(), ordered.Select(o => Follows(o.Element, width: false)).Max());
        var tied = parts.Where(p => p.Parent == common && UIPlacement.IsFree(p)).GroupBy(p => p.Anchor).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;

        var panel = new Panel
        {
            Name = stack.Mode == LayoutMode.Absolute ? "Group" : stack.Mode.ToString(), Layout = stack.Mode, Gap = stack.Gap, GridColumns = stack.Columns, AlignItems = stack.Align,
            Padding = Thickness.Zero,
        };
        GiveNames(panel);
        common.InsertChild(index, panel);
        foreach (var (element, place) in ordered)
        {
            var (fillsWidth, fillsHeight) = (Follows(element, true) != Follow.No, Follows(element, false) != Follow.No);
            Settle(element, panel, place);
            panel.AddChild(element);
            if (stack.Mode == LayoutMode.Absolute)
            {
                (element.Left, element.Top) = (UIUnit.Pixels(MathF.Round(place.X - whole.X)), UIUnit.Pixels(MathF.Round(place.Y - whole.Y)));
            }

            Fill(element, stack.Mode, width: true, fillsWidth, place.Width, whole.Width);
            Fill(element, stack.Mode, width: false, fillsHeight, place.Height, whole.Height);
        }

        if (common.Layout == LayoutMode.Absolute)
        {
            PutFree(panel, common, whole, tied, wide, tall);
        }

        if (stack.Mode != LayoutMode.Absolute)
        {
            (panel.Width, panel.Height) = (wide == Follow.No ? UIUnit.Auto : panel.Width, tall == Follow.No ? UIUnit.Auto : panel.Height); // as large as what is in it
        }
        else if (common.Layout != LayoutMode.Absolute)
        {
            (panel.Width, panel.Height) = (UIUnit.Pixels(MathF.Round(whole.Width)), UIUnit.Pixels(MathF.Round(whole.Height)));
        }

        Selected = panel;
        return stack;
    }

    /// <summary>Takes the selected panels apart: what was in them stays where it is, in what held the panel, and is selected.</summary>
    public bool Ungroup()
    {
        List<UIElement> freed = [];
        foreach (var panel in SelectedParts.Where(p => p is Panel && p.Children.Count > 0))
        {
            var (parent, index, inside) = (panel.Parent!, IndexIn(panel.Parent!, panel), panel.ContentBounds);
            var (wide, tall) = (Follows(panel, true), Follows(panel, false));
            foreach (var child in panel.Children.ToList())
            {
                var place = child.Bounds;
                var (fillsWidth, fillsHeight) = (MathF.Abs(place.Width - inside.Width) < 1f, MathF.Abs(place.Height - inside.Height) < 1f);
                Settle(child, parent, place);
                panel.RemoveChild(child);
                parent.InsertChild(index++, child);
                if (parent.Layout == LayoutMode.Absolute)
                {
                    PutFree(child, parent, place, panel.Anchor, fillsWidth ? wide : Follow.No, fillsHeight ? tall : Follow.No);
                }

                freed.Add(child);
            }

            parent.RemoveChild(panel);
        }

        if (freed.Count > 0)
        {
            Select(freed);
        }

        return freed.Count > 0;
    }

    /// <summary>What a drag of these would put them into at a point: the deepest there that holds others; the rim of a row or a column is still its parent's.</summary>
    /// <param name="own">What holds them now: they are in it up to its very edge.</param>
    public UIElement HolderAt(Vector2 point, IReadOnlyCollection<UIElement> moving, float rim, UIElement? own = null)
    {
        ArgumentNullException.ThrowIfNull(moving);
        var holder = Root;
        for (var next = holder; next is not null;)
        {
            holder = next;
            next = EditableChildren(holder).OrderBy(c => c.ZIndex).Reverse()
                .FirstOrDefault(c => c.Visible && !moving.Contains(c) && Deflated(c.ClipBounds, c != own && (c is ScrollView || c.Layout != LayoutMode.Absolute) ? rim : 0f).Contains(point));
            if (next is not null && !UIPlacement.IsContainer(next))
            {
                break; // on a button: it goes where the button is
            }
        }

        return holder;
    }

    /// <summary>Moves elements into another, in the order they have, as its children from <paramref name="index"/> on; each keeps the size it is seen with.</summary>
    /// <param name="index">Counted among the children that do not move.</param>
    /// <param name="places">Where each is seen; null: where the last layout has them.</param>
    public bool MoveInto(IReadOnlyList<UIElement> elements, UIElement holder, int index, Func<UIElement, Rect>? places = null)
    {
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(holder);
        var into = holder is ScrollView scroll ? scroll.Content : holder;
        if (elements.Count == 0 || !elements.All(e => e != Root && e.Parent is not null && CanMoveInto(e, holder)))
        {
            return false;
        }

        var ordered = Root.Descendants().Where(elements.Contains).ToList();
        var before = into.Children.ToList();
        var from = ordered.ConvertAll(e => (Parent: e.Parent!, Place: places?.Invoke(e) ?? e.Bounds));
        for (var i = 0; i < ordered.Count; i++)
        {
            if (from[i].Parent != into)
            {
                Settle(ordered[i], into, from[i].Place);
            }

            from[i].Parent.RemoveChild(ordered[i]);
        }

        index = Math.Clamp(index, 0, into.Children.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            into.InsertChild(index + i, ordered[i]);
            if (from[i].Parent != into && into.Layout == LayoutMode.Absolute)
            {
                PutFree(ordered[i], into, from[i].Place, null, Follow.No, Follow.No);
            }
        }

        Select([.. elements]);
        return !before.SequenceEqual(into.Children);
    }

    /// <summary>How a side of an element follows the size of what holds it.</summary>
    private enum Follow
    {
        No,
        Percent,
        Edges,
    }

    private static Follow Follows(UIElement element, bool width) =>
        (width ? UIPlacement.HoldsWidth(element) : UIPlacement.HoldsHeight(element)) ? Follow.Edges : (width ? element.Width : element.Height).Kind == UIUnitKind.Percent ? Follow.Percent : Follow.No;

    /// <summary>Lets go of what tied an element to its parent, before it gets another. A size the parent gave it becomes its own.</summary>
    private static void Settle(UIElement element, UIElement to, Rect place)
    {
        var parent = element.Parent!;
        (element.Width, element.Height) = (Own(width: true), Own(width: false));
        (element.Anchor, element.Pivot, element.Left, element.Top, element.Right, element.Bottom) = (Vector2.Zero, Vector2.Zero, UIUnit.Pixels(0f), UIUnit.Pixels(0f), UIUnit.Auto, UIUnit.Auto);
        if (parent.Layout != to.Layout)
        {
            (element.FlexGrow, element.FlexShrink, element.FlexFrom, element.AlignSelf) = (0f, 0f, FlexFrom.Content, null);
        }

        UIUnit Own(bool width)
        {
            var (length, now) = width ? (element.Width, place.Width) : (element.Height, place.Height);
            var along = parent.Layout == (width ? LayoutMode.Row : LayoutMode.Column);
            var given = parent.Layout switch
            {
                LayoutMode.Absolute => Follows(element, width) != Follow.No,
                LayoutMode.Grid => width && length.IsAuto,
                _ => along ? (element.FlexGrow > 0f || element.FlexShrink > 0f) && parent.Layout != to.Layout : length.IsAuto && (element.AlignSelf ?? parent.AlignItems) == Align.Stretch,
            };
            return given || length.Kind == UIUnitKind.Percent ? UIUnit.Pixels(MathF.Round(now)) : length;
        }
    }

    /// <summary>What was as wide as the screen let it be stays so in its panel: a part of it across, and along a row what the others leave.</summary>
    private static void Fill(UIElement element, LayoutMode mode, bool width, bool fills, float now, float whole)
    {
        if (!fills || whole <= 0f)
        {
            return;
        }

        var along = mode == (width ? LayoutMode.Row : LayoutMode.Column);
        var length = along ? UIUnit.Auto : UIUnit.Percent(MathF.Round(now / whole * 100f, 1));
        (element.Width, element.Height) = width ? (length, element.Height) : (element.Width, length);
        element.FlexGrow = along ? 1f : element.FlexGrow;
    }

    /// <summary>Puts an element where it is to be seen, tied to a point of its parent, or to the edges or the part of it that it followed.</summary>
    private static void PutFree(UIElement element, UIElement parent, Rect place, Vector2? anchor, Follow wide, Follow tall)
    {
        var area = parent.ContentBounds;
        static float Near(float at, float length) => at < length / 3f ? 0f : at > length * 2f / 3f ? 1f : 0.5f;
        var tied = anchor ?? new Vector2(Near(place.Center.X - area.X, area.Width), Near(place.Center.Y - area.Y, area.Height));
        (element.Anchor, element.Pivot) = (tied, tied);
        var margin = element.Margin;
        (element.Left, element.Right, var width) = Side(element.Width, wide, place.X - area.X - margin.Left, place.Width, area.Width, tied.X, margin.Horizontal);
        (element.Top, element.Bottom, var height) = Side(element.Height, tall, place.Y - area.Y - margin.Top, place.Height, area.Height, tied.Y, margin.Vertical);
        (element.Width, element.Height) = (width, height);
        if (wide == Follow.Edges)
        {
            (element.Anchor, element.Pivot) = (new Vector2(0f, element.Anchor.Y), new Vector2(0.5f, element.Pivot.Y));
        }

        if (tall == Follow.Edges)
        {
            (element.Anchor, element.Pivot) = (new Vector2(element.Anchor.X, 0f), new Vector2(element.Pivot.X, 0.5f));
        }

        static (UIUnit Start, UIUnit End, UIUnit Length) Side(UIUnit length, Follow follow, float at, float now, float area, float anchor, float margins) => follow switch
        {
            Follow.Edges => (UIUnit.Pixels(MathF.Round(at)), UIUnit.Pixels(MathF.Round(area - at - now - margins)), UIUnit.Auto),
            Follow.Percent when area > 0f => (UIUnit.Pixels(MathF.Round(at - (area * anchor) + (now * anchor))), UIUnit.Auto, UIUnit.Percent(MathF.Round(now / area * 100f, 2))),
            _ => (UIUnit.Pixels(MathF.Round(at - (area * anchor) + (now * anchor))), UIUnit.Auto, length),
        };
    }

    private static Rect Union(Rect a, Rect b)
    {
        var (x, y) = (MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y));
        return new Rect(x, y, MathF.Max(a.X + a.Width, b.X + b.Width) - x, MathF.Max(a.Y + a.Height, b.Y + b.Height) - y);
    }

    /// <summary>A rectangle without its rim; a small one keeps its middle half.</summary>
    private static Rect Deflated(Rect r, float by)
    {
        var (x, y) = (MathF.Min(by, r.Width / 4f), MathF.Min(by, r.Height / 4f));
        return new Rect(r.X + x, r.Y + y, r.Width - (2f * x), r.Height - (2f * y));
    }
}
