// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>Makes one outline of tiles of any shape that lie side by side. Corners are counted in fine steps, so that they meet exactly.</summary>
internal static class TileOutlines
{
    private const int Fine = 1024;

    private readonly record struct Point(int X, int Y);

    /// <summary>
    /// The edges of the shapes as closed loops in cells, the solid side on the left: counter-clockwise around tiles, clockwise
    /// around holes, without corners in straight lines. What two neighbours share of the line between them is inside, and gone.
    /// </summary>
    /// <param name="cells">Cells with the corners of their solid part, counter-clockwise, from 0 to 1.</param>
    public static List<IReadOnlyList<Vector2>> Around(IEnumerable<(int X, int Y, IReadOnlyList<Vector2> Shape)> cells)
    {
        var edges = new Dictionary<Point, List<Point>>();
        void Edge(Point from, Point to)
        {
            if (!edges.TryGetValue(from, out var ways))
            {
                edges[from] = ways = [];
            }

            ways.Add(to);
        }

        // Lines between two cells: what goes one way along them, and what goes the other.
        var borders = new Dictionary<(bool Upright, int Line, int At), (List<(int From, int To)> Onwards, List<(int From, int To)> Back)>();
        foreach (var (x, y, shape) in cells.OrderBy(c => c.Y).ThenBy(c => c.X))
        {
            var corners = shape.Select(p => new Point((x * Fine) + (int)MathF.Round(p.X * Fine), (y * Fine) + (int)MathF.Round(p.Y * Fine))).ToList();
            for (var i = 0; i < corners.Count; i++)
            {
                var (from, to) = (corners[i], corners[(i + 1) % corners.Count]);
                if (from == to)
                {
                    continue;
                }

                var upright = from.X == to.X;
                if (!(upright ? from.X % Fine == 0 : from.Y == to.Y && from.Y % Fine == 0))
                {
                    Edge(from, to);
                    continue;
                }

                var key = upright ? (true, from.X, y) : (false, from.Y, x);
                if (!borders.TryGetValue(key, out var border))
                {
                    borders[key] = border = ([], []);
                }

                var (start, end) = upright ? (from.Y, to.Y) : (from.X, to.X);
                (start < end ? border.Onwards : border.Back).Add((Math.Min(start, end), Math.Max(start, end)));
            }
        }

        foreach (var ((upright, line, _), (onwards, back)) in borders)
        {
            Point On(int at) => upright ? new Point(line, at) : new Point(at, line);
            foreach (var (from, to) in Without(onwards, back))
            {
                Edge(On(from), On(to));
            }

            foreach (var (from, to) in Without(back, onwards))
            {
                Edge(On(to), On(from));
            }
        }

        var loops = new List<IReadOnlyList<Vector2>>();
        while (edges.Count > 0)
        {
            var start = edges.Keys.First();
            var at = start;
            Point? way = null;
            var loop = new List<Point>();
            do
            {
                // Where two tiles touch by a corner two edges leave it: the one most to the left stays with the tile the loop goes around.
                var ways = edges[at];
                var next = way is { } came && ways.Count > 1 ? ways.MaxBy(w => Turn(came, new Point(w.X - at.X, w.Y - at.Y))) : ways[0];
                ways.Remove(next);
                if (ways.Count == 0)
                {
                    edges.Remove(at);
                }

                var turned = new Point(next.X - at.X, next.Y - at.Y);
                if (way is not { } before || !Straight(before, turned))
                {
                    loop.Add(at);
                }

                (at, way) = (next, turned);
            }
            while (at != start);
            if (loop.Count > 1 && Straight(way!.Value, new Point(loop[1].X - loop[0].X, loop[1].Y - loop[0].Y)))
            {
                loop.RemoveAt(0); // it began in the middle of a straight line
            }

            if (loop.Count > 2)
            {
                loops.Add([.. loop.Select(p => new Vector2((float)p.X / Fine, (float)p.Y / Fine))]);
            }
        }

        return loops;
    }

    /// <summary>A shape as parts that bend nowhere inwards, of 8 corners at most: what physics boxes are made of.</summary>
    public static IEnumerable<IReadOnlyList<Vector2>> Convex(IReadOnlyList<Vector2> shape)
    {
        static float Side(Vector2 a, Vector2 b, Vector2 c) => ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
        if (shape.Count <= 8 && Enumerable.Range(0, shape.Count).All(i => Side(shape[i], shape[(i + 1) % shape.Count], shape[(i + 2) % shape.Count]) >= 0f))
        {
            yield return shape;
            yield break;
        }

        // Cuts one corner after the other off, each with nothing of the shape inside.
        var left = shape.ToList();
        while (left.Count > 2)
        {
            var cut = -1;
            for (var i = 0; i < left.Count && cut < 0; i++)
            {
                var (a, b, c) = (left[(i + left.Count - 1) % left.Count], left[i], left[(i + 1) % left.Count]);
                if (Side(a, b, c) > 0f && !left.Exists(p => p != a && p != b && p != c && Side(a, b, p) >= 0f && Side(b, c, p) >= 0f && Side(c, a, p) >= 0f))
                {
                    cut = i;
                    yield return [a, b, c];
                }
            }

            left.RemoveAt(Math.Max(0, cut)); // none: a corner in a straight line
        }
    }

    /// <summary>What of the first stretches none of the others cover.</summary>
    private static IEnumerable<(int From, int To)> Without(List<(int From, int To)> stretches, List<(int From, int To)> others)
    {
        foreach (var (from, to) in stretches)
        {
            var at = from;
            foreach (var other in others.Where(o => o.To > from && o.From < to).OrderBy(o => o.From))
            {
                if (other.From > at)
                {
                    yield return (at, other.From);
                }

                at = Math.Max(at, other.To);
            }

            if (at < to)
            {
                yield return (at, to);
            }
        }
    }

    private static bool Straight(Point a, Point b) => ((long)a.X * b.Y) - ((long)a.Y * b.X) == 0 && ((long)a.X * b.X) + ((long)a.Y * b.Y) > 0;

    /// <summary>How far to the left a way turns, from just short of a half turn to the right; straight back comes last.</summary>
    private static double Turn(Point way, Point next)
    {
        var angle = Math.Atan2(((double)way.X * next.Y) - ((double)way.Y * next.X), ((double)way.X * next.X) + ((double)way.Y * next.Y));
        return angle > Math.PI - 1e-9 ? -Math.PI : angle;
    }
}
