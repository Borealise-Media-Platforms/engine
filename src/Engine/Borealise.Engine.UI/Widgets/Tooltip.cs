// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-11.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI.Widgets;

/// <summary>
/// The popup the context shows for <see cref="UIElement.Tooltip"/>: a box beside the element (above it, or below when
/// there is no room), with a pixel arrow pointing at the element's middle. It is as wide as its text, which wraps past
/// <see cref="MaxTextWidth"/>.
/// </summary>
public sealed class Tooltip : Label
{
    /// <summary>The arrow's height in UI pixels.</summary>
    public const float ArrowSize = 5f;

    /// <summary>Space between the arrow's tip and the element, and the least between the box and the screen's edge.</summary>
    public const float Spacing = 4f;

    /// <summary>The widest the box gets before its text wraps.</summary>
    public const float MaxTextWidth = 280f;

    public Tooltip() => HitTestVisible = false;

    /// <summary>The box is below the element (no room above it), so the arrow points up.</summary>
    public bool Below { get; private set; }

    /// <summary>The arrow's middle, from the box's left edge.</summary>
    public float ArrowX { get; private set; }

    /// <summary>Sizes the box to its text and places it beside <paramref name="anchor"/>, inside <paramref name="viewport"/>. Call once it is in a context.</summary>
    public void Place(Rect anchor, Vector2 viewport)
    {
        // As wide as its text on one line; only a longer text wraps (a wrapped label takes all the width it is given).
        Wrap = false;
        var size = LayoutEngine.Size(this, float.PositiveInfinity, float.PositiveInfinity, false, false);
        if (size.X > MaxTextWidth)
        {
            Wrap = true;
            size = LayoutEngine.Size(this, MaxTextWidth, float.PositiveInfinity, false, false);
        }

        var (width, height) = (MathF.Ceiling(size.X), MathF.Ceiling(size.Y));
        var x = Math.Clamp(anchor.Center.X - (width / 2f), Spacing, MathF.Max(Spacing, viewport.X - width - Spacing));
        var y = anchor.Y - Spacing - ArrowSize - height;
        Below = y < Spacing;
        if (Below)
        {
            y = anchor.Y + anchor.Height + Spacing + ArrowSize;
        }

        ArrowX = Math.Clamp(anchor.Center.X - x, ArrowSize + 2f, MathF.Max(ArrowSize + 2f, width - ArrowSize - 2f));
        (Left, Top, Width, Height) = (x, y, width, height);
    }

    protected internal override void Paint(UIPainter painter, in ResolvedStyle style)
    {
        ArgumentNullException.ThrowIfNull(painter);
        base.Paint(painter, style);

        // Rows of whole pixels, the border's colour one border wider, so the arrow is crisp at any scale and joins the
        // box over its border line.
        var b = MathF.Max(0f, MathF.Round(style.BorderWidth));
        var middle = MathF.Round(Bounds.X + ArrowX);
        var edge = Below ? Bounds.Y + b : Bounds.Y + Bounds.Height - b;
        var step = Below ? -1f : 1f;
        for (var k = 0; k <= ArrowSize + b; k++)
        {
            Row(painter, middle, edge, step, k, (2f * (ArrowSize + b - k)) + 1f, style.BorderColor);
        }

        for (var k = 0; k <= ArrowSize; k++)
        {
            Row(painter, middle, edge, step, k, (2f * (ArrowSize - k)) + 1f, style.Background);
        }
    }

    private static void Row(UIPainter painter, float middle, float edge, float step, int k, float width, Color color)
    {
        var y = step > 0f ? edge + k : edge - k - 1f;
        painter.FillSolid(new Rect(middle - (width / 2f), y, width, 1f), color);
    }
}
