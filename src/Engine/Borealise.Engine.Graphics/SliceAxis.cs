// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Graphics;

/// <summary>A piece of a side: from where to where it is drawn, and which texels it shows.</summary>
public readonly record struct AxisPiece(float From, float To, float SourceFrom, float SourceTo);

/// <summary>
/// Cuts one side of a picture for a box of another size: its two ends keep their size, what is between them is stretched, or repeated. Done for
/// both sides it is a nine-slice.
/// </summary>
public static class SliceAxis
{
    /// <param name="into">Gets the pieces, in their order; three do when nothing is repeated.</param>
    /// <param name="length">How long the box is.</param>
    /// <param name="texels">How long the picture is.</param>
    /// <param name="start">Texels of the first end.</param>
    /// <param name="end">Texels of the last one.</param>
    /// <param name="scale">How long a texel of the ends (and of what is repeated) is. Ends that do not fit shrink evenly.</param>
    /// <param name="shift">So far on the repeated part has moved.</param>
    /// <param name="seenFrom">Copies before this are left out.</param>
    /// <param name="seenTo">Copies after this are left out.</param>
    /// <returns>How many pieces there are; -1 when they do not fit into <paramref name="into"/>.</returns>
    public static int Cut(Span<AxisPiece> into, float length, float texels, float start, float end, float scale, bool repeat = false, float shift = 0f, float seenFrom = float.NegativeInfinity, float seenTo = float.PositiveInfinity)
    {
        var (first, last) = (start * scale, end * scale);
        if (first + last > length && first + last > 0f)
        {
            (first, last) = (first / (first + last) * length, last / (first + last) * length);
        }

        var count = 0;
        if (!Add(into, ref count, new AxisPiece(0f, first, 0f, start)))
        {
            return -1;
        }

        var (from, to, source) = (first, length - last, texels - end - start);
        var step = source * scale;
        if (!repeat)
        {
            if (!Add(into, ref count, new AxisPiece(from, to, start, texels - end)))
            {
                return -1;
            }
        }
        else if (step > 0f && to > from)
        {
            var origin = from + (shift - (MathF.Floor(shift / step) * step));
            for (var copy = MathF.Floor((MathF.Max(from, seenFrom) - origin) / step); origin + (copy * step) < MathF.Min(to, seenTo); copy++)
            {
                var (left, right) = (origin + (copy * step), origin + ((copy + 1f) * step));
                var (a, b) = (MathF.Max(left, from), MathF.Min(right, to));
                if (!Add(into, ref count, new AxisPiece(a, b, start + ((a - left) / step * source), start + ((b - left) / step * source))))
                {
                    return -1;
                }
            }
        }

        return Add(into, ref count, new AxisPiece(length - last, length, texels - end, texels)) ? count : -1;
    }

    private static bool Add(Span<AxisPiece> into, ref int count, AxisPiece piece)
    {
        if (piece.To <= piece.From || piece.SourceTo <= piece.SourceFrom)
        {
            return true; // nothing of it to see
        }

        if (count == into.Length)
        {
            return false;
        }

        into[count++] = piece;
        return true;
    }
}
