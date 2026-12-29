// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;

namespace Borealise.Engine.Editor.Services;

/// <summary>How wide or tall an element is, as the question the UI Editor asks: one choice in place of a unit, a share and a start.</summary>
public enum UISizing
{
    /// <summary>A number of pixels.</summary>
    Pixels,

    /// <summary>A percentage of its parent.</summary>
    Percent,

    /// <summary>What is in it decides.</summary>
    FitsContent,

    /// <summary>In a free place: as far as the edges it holds.</summary>
    BetweenEdges,

    /// <summary>In a row or a column: its content and what the others leave.</summary>
    RestOfSpace,

    /// <summary>In a row or a column: as much as every other one with this choice.</summary>
    EqualParts,
}

/// <summary>Reads and sets <see cref="UISizing"/>.</summary>
public static class UISizes
{
    /// <summary>What an element can be there: one in a row can share the row's width, a free one can hold two edges.</summary>
    public static IReadOnlyList<UISizing> Choices(UIElement element, bool width)
    {
        ArgumentNullException.ThrowIfNull(element);
        List<UISizing> choices = [UISizing.Pixels, UISizing.Percent, UISizing.FitsContent];
        if (UIPlacement.IsFree(element))
        {
            choices.Add(UISizing.BetweenEdges);
        }
        else if (IsShared(element, width))
        {
            choices.AddRange([UISizing.RestOfSpace, UISizing.EqualParts]);
        }

        return choices;
    }

    /// <summary>Whether this side is along the row or the column the element is in.</summary>
    public static bool IsShared(UIElement element, bool width) => element?.Parent?.Layout == (width ? LayoutMode.Row : LayoutMode.Column);

    public static UISizing Of(UIElement element, bool width)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (width ? UIPlacement.HoldsWidth(element) : UIPlacement.HoldsHeight(element))
        {
            return UISizing.BetweenEdges;
        }

        var length = width ? element.Width : element.Height;
        if (IsShared(element, width) && element.FlexGrow > 0f)
        {
            return element.FlexFrom == FlexFrom.Zero || (width && length is { Kind: not UIUnitKind.Auto, Value: 0f }) ? UISizing.EqualParts : UISizing.RestOfSpace;
        }

        return length.Kind switch
        {
            UIUnitKind.Pixels => UISizing.Pixels,
            UIUnitKind.Percent => UISizing.Percent,
            _ => UISizing.FitsContent,
        };
    }

    /// <summary>Makes an element's side that; it stays as large as it is now where the choice allows it.</summary>
    public static void Set(UIElement element, bool width, UISizing sizing)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (Of(element, width) == sizing || !Choices(element, width).Contains(sizing))
        {
            return;
        }

        var (now, area) = width ? (element.Bounds.Width, element.Parent?.ContentBounds.Width ?? 0f) : (element.Bounds.Height, element.Parent?.ContentBounds.Height ?? 0f);
        if (sizing == UISizing.BetweenEdges)
        {
            UIPlacement.Stretch(element, width, !width, keepPlace: true);
            return;
        }

        SetLength(element, width, sizing switch
        {
            UISizing.Pixels => UIUnit.Pixels(MathF.Round(now)),
            UISizing.Percent => UIUnit.Percent(area > 0f ? MathF.Round(Math.Min(100f, now / area * 100f), 1) : 100f),
            _ => UIUnit.Auto,
        });
        if (sizing is UISizing.RestOfSpace or UISizing.EqualParts)
        {
            (element.FlexGrow, element.FlexFrom) = (1f, sizing == UISizing.EqualParts ? FlexFrom.Zero : FlexFrom.Content);
        }
    }

    /// <summary>Gives a side a length of its own: it no longer holds two edges, and takes no share of its row.</summary>
    public static void SetLength(UIElement element, bool width, UIUnit length)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (width ? UIPlacement.HoldsWidth(element) : UIPlacement.HoldsHeight(element))
        {
            // It keeps its first edge.
            (element.Anchor, element.Pivot) = width ? (new Vector2(0f, element.Anchor.Y), new Vector2(0f, element.Pivot.Y)) : (new Vector2(element.Anchor.X, 0f), new Vector2(element.Pivot.X, 0f));
            (element.Right, element.Bottom) = width ? (UIUnit.Auto, element.Bottom) : (element.Right, UIUnit.Auto);
        }

        if (IsShared(element, width))
        {
            (element.FlexGrow, element.FlexFrom) = (0f, FlexFrom.Content);
        }

        (element.Width, element.Height) = width ? (length, element.Height) : (element.Width, length);
        element.InvalidateLayout();
    }
}
