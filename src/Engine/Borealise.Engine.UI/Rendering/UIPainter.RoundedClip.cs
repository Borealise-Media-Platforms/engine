// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI;

/// <summary>
/// Rounded clips: an element with <see cref="Overflow.Clip"/> and a corner radius cuts what its children draw to its
/// rounded shape, not just its rectangle (a colored strip at the bottom of a rounded card). Quads that reach into a
/// corner are cut in rows one pixel high, each as wide as the curve allows, with the partly covered pixel at either
/// end drawn at its coverage, so the edge is smooth.
/// </summary>
public sealed partial class UIPainter
{
    private Rect _round; // framebuffer pixels; the rounded clip in force (with _roundRadius > 0)
    private float _roundRadius;

    /// <summary>
    /// Restricts drawing to <paramref name="logical"/> (intersected with the current clip) and, with a
    /// <paramref name="roundRadius"/>, to <paramref name="round"/> with rounded corners, until <see cref="PopClip"/>.
    /// </summary>
    public void PushClip(Rect logical, Rect round, float roundRadius)
    {
        PushClip(logical);
        if (roundRadius > 0f && round.Width > 0f && round.Height > 0f)
        {
            var box = Transform(Scale(round));
            (_round, _roundRadius) = (box, MathF.Min(roundRadius * PixelScale * _scale, MathF.Min(box.Width, box.Height) / 2f));
        }
    }

    /// <summary>Emits the clipped box <paramref name="x0"/>..<paramref name="y1"/> of a quad, cut to the rounded clip.</summary>
    private void Clipped(Texture2D texture, Rect dest, Rect src, Color tl, Color tr, Color br, Color bl, float x0, float y0, float x1, float y1)
    {
        var (left, top, right, bottom, r) = (_round.X, _round.Y, _round.X + _round.Width, _round.Y + _round.Height, _roundRadius);
        if (r <= 0f || (x0 >= left + r && x1 <= right - r) || (y0 >= top + r && y1 <= bottom - r))
        {
            Piece(texture, dest, src, tl, tr, br, bl, x0, y0, x1, y1, 1f); // clear of the corners
            return;
        }

        var (middleTop, middleBottom) = (MathF.Max(y0, top + r), MathF.Min(y1, bottom - r));
        if (middleBottom > middleTop)
        {
            Piece(texture, dest, src, tl, tr, br, bl, x0, middleTop, x1, middleBottom, 1f);
        }

        for (var y = y0; y < MathF.Min(y1, top + r);)
        {
            y = Row(texture, dest, src, tl, tr, br, bl, x0, x1, y, MathF.Min(y1, top + r));
        }

        for (var y = MathF.Max(y0, bottom - r); y < y1;)
        {
            y = Row(texture, dest, src, tl, tr, br, bl, x0, x1, y, y1);
        }
    }

    /// <summary>One pixel row (or less) of a corner band from <paramref name="y"/>; returns where the next starts.</summary>
    private float Row(Texture2D texture, Rect dest, Rect src, Color tl, Color tr, Color br, Color bl, float x0, float x1, float y, float end)
    {
        var next = MathF.Min(end, MathF.Floor(y) + 1f);
        var (left, top, right, bottom, r) = (_round.X, _round.Y, _round.X + _round.Width, _round.Y + _round.Height, _roundRadius);
        var middle = (y + next) / 2f;
        var dy = middle < top + r ? top + r - middle : middle - (bottom - r);
        var inset = r - MathF.Sqrt(MathF.Max(0f, (r * r) - (dy * dy)));
        var (from, to) = (left + inset, right - inset);
        var (fullFrom, fullTo) = (MathF.Max(x0, MathF.Ceiling(from)), MathF.Min(x1, MathF.Floor(to)));
        if (fullTo > fullFrom)
        {
            Piece(texture, dest, src, tl, tr, br, bl, fullFrom, y, fullTo, next, 1f);
        }

        Edge(MathF.Floor(from), MathF.Ceiling(from), MathF.Ceiling(from) - from);
        Edge(MathF.Floor(to), MathF.Ceiling(to), to - MathF.Floor(to));
        return next;

        void Edge(float a, float b, float coverage)
        {
            var (ea, eb) = (MathF.Max(x0, a), MathF.Min(x1, b));
            if (eb > ea && coverage > 0f)
            {
                Piece(texture, dest, src, tl, tr, br, bl, ea, y, eb, next, coverage);
            }
        }
    }
}
