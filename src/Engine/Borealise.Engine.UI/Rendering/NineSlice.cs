// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI;

/// <summary>
/// Nine-slice layout: a texture cut by four lines into corners (drawn at their size), edges (stretched along one axis)
/// and a centre (stretched both ways), so a small frame fits any box without distorting its corners. Pixel art scales
/// its corners by a whole <c>scale</c> to keep them crisp.
/// </summary>
public static class NineSlice
{
    /// <summary>
    /// The pieces to draw: destination rectangles in <paramref name="dest"/>'s units and source rectangles in texels.
    /// <paramref name="slice"/> is the frame's width on each side, in texels; <paramref name="scale"/> is how many
    /// destination units one texel of the frame covers. Corners shrink evenly when the box is smaller than the frame;
    /// empty pieces are left out.
    /// </summary>
    public static IReadOnlyList<(Rect Dest, Rect Source)> Pieces(Rect dest, float textureWidth, float textureHeight, Thickness slice, float scale = 1f)
    {
        Span<AxisPiece> across = stackalloc AxisPiece[3], down = stackalloc AxisPiece[3];
        across = across[..SliceAxis.Cut(across, dest.Width, textureWidth, slice.Left, slice.Right, scale)];
        down = down[..SliceAxis.Cut(down, dest.Height, textureHeight, slice.Top, slice.Bottom, scale)];
        var pieces = new List<(Rect, Rect)>(9);
        foreach (var y in down)
        {
            foreach (var x in across)
            {
                pieces.Add(Piece(dest, x, y));
            }
        }

        return pieces;
    }

    internal static (Rect Dest, Rect Source) Piece(Rect dest, in AxisPiece x, in AxisPiece y) =>
        (new Rect(dest.X + x.From, dest.Y + y.From, x.To - x.From, y.To - y.From), new Rect(x.SourceFrom, y.SourceFrom, x.SourceTo - x.SourceFrom, y.SourceTo - y.SourceFrom));
}
