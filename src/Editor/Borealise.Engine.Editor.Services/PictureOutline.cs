// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>The line around what can be seen of a picture, for a <see cref="PolygonCollider2D"/>.</summary>
public static class PictureOutline
{
    private const byte Seen = 96; // of 255: a soft edge counts from about its middle

    /// <summary>
    /// The largest part that is in one piece, with at most <paramref name="most"/> corners. The places are 0 to 1 from the picture's bottom-left.
    /// Empty when nothing can be seen.
    /// </summary>
    /// <param name="pixels">RGBA, the top row first.</param>
    public static IReadOnlyList<Vector2> Of(int width, int height, byte[] pixels, int most = 24)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentOutOfRangeException.ThrowIfLessThan(most, 4);
        Vector2[] square = [new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f)];
        var cells = Enumerable.Range(0, width * height).Where(i => pixels[(i * 4) + 3] >= Seen).Select(i => (i % width, height - 1 - (i / width), (IReadOnlyList<Vector2>)square));
        if (TileOutlines.Around(cells).MaxBy(Area) is not { } around)
        {
            return [];
        }

        for (var off = 0.5f; ; off *= 1.3f)
        {
            var fewer = Simple(around, off);
            if (fewer.Count < 3)
            {
                var (min, max) = (around.Aggregate(Vector2.Min), around.Aggregate(Vector2.Max));
                fewer = [min, new(max.X, min.Y), max, new(min.X, max.Y)];
            }

            if (fewer.Count <= most && PolygonShapes2D.IsSimple(fewer))
            {
                return [.. fewer.Select(p => new Vector2(p.X / width, p.Y / height))];
            }
        }
    }

    /// <summary>Leaves out the corners that lie no farther than <paramref name="off"/> from the line without them.</summary>
    private static List<Vector2> Simple(IReadOnlyList<Vector2> loop, float off)
    {
        // Two corners that surely stay: one, and the one farthest from it.
        var far = Enumerable.Range(0, loop.Count).MaxBy(i => Vector2.Distance(loop[0], loop[i]));
        var kept = new SortedSet<int> { 0, far };
        Keep(0, far);
        Keep(far, loop.Count);
        return [.. kept.Select(i => loop[i])];

        void Keep(int from, int to)
        {
            var (worst, at) = (off, -1);
            for (var i = from + 1; i < to; i++)
            {
                var distance = Distance(loop[i], loop[from], loop[to % loop.Count]);
                if (distance > worst)
                {
                    (worst, at) = (distance, i);
                }
            }

            if (at > 0)
            {
                kept.Add(at);
                Keep(from, at);
                Keep(at, to);
            }
        }
    }

    /// <summary>From a point to the stretch between two others.</summary>
    internal static float Distance(Vector2 point, Vector2 from, Vector2 to) => Vector2.Distance(point, Nearest(point, from, to));

    internal static Vector2 Nearest(Vector2 point, Vector2 from, Vector2 to)
    {
        var way = to - from;
        var length = Vector2.Dot(way, way);
        return length <= 0f ? from : from + (way * Math.Clamp(Vector2.Dot(point - from, way) / length, 0f, 1f));
    }

    private static float Area(IReadOnlyList<Vector2> loop) =>
        Enumerable.Range(0, loop.Count).Sum(i => (loop[i].X * loop[(i + 1) % loop.Count].Y) - (loop[(i + 1) % loop.Count].X * loop[i].Y));
}
