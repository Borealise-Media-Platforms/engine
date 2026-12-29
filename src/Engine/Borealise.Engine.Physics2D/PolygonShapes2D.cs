// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>What a <see cref="PolygonCollider2D"/> is made of: the physics takes only parts that bend nowhere inwards, of 8 corners at most.</summary>
public static class PolygonShapes2D
{
    private const int MostCorners = 8;

    /// <summary>At least three corners that enclose something, and no edge crosses another.</summary>
    public static bool IsSimple(IReadOnlyList<Vector2> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        return points.Count > 2 && MathF.Abs(Area(points)) > 1e-6f && !Crossings(points).Any();
    }

    /// <summary>The edges that cross another one, by their first corner.</summary>
    public static IEnumerable<int> Crossings(IReadOnlyList<Vector2> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        for (var i = 0; i < points.Count; i++)
        {
            for (var j = 0; j < points.Count; j++)
            {
                if (j == i || (j + 1) % points.Count == i || (i + 1) % points.Count == j)
                {
                    continue; // meets it at a corner
                }

                if (Cross(points[i], points[(i + 1) % points.Count], points[j], points[(j + 1) % points.Count]))
                {
                    yield return i;
                    break;
                }
            }
        }
    }

    /// <summary>The solid outline, counter-clockwise: the corners as they are, or a line around them all while edges cross; empty when nothing is inside.</summary>
    public static IReadOnlyList<Vector2> Solid(IReadOnlyList<Vector2> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (IsSimple(points))
        {
            return Area(points) > 0f ? points : [.. points.Reverse()];
        }

        var around = Around(points);
        return around.Count > 2 && Area(around) > 1e-6f ? around : [];
    }

    /// <summary>The outline in parts the physics takes.</summary>
    public static IReadOnlyList<IReadOnlyList<Vector2>> Parts(IReadOnlyList<Vector2> points)
    {
        var solid = Solid(points);
        if (solid.Count == 0)
        {
            return [];
        }

        var parts = TileOutlines.Convex(solid).Select(p => p.ToList()).ToList();
        for (var i = 0; i < parts.Count; i++)
        {
            for (var j = i + 1; j < parts.Count; j++)
            {
                if (Joined(parts[i], parts[j]) is { } joined)
                {
                    parts[i] = joined;
                    parts.RemoveAt(j);
                    j = i; // the larger one may take one it could not before
                }
            }
        }

        return parts;
    }

    /// <summary>Two parts with a common edge as one, when that is still one the physics takes.</summary>
    private static List<Vector2>? Joined(List<Vector2> a, List<Vector2> b)
    {
        for (var i = 0; i < a.Count; i++)
        {
            var at = b.IndexOf(a[(i + 1) % a.Count]);
            if (at < 0 || b[(at + 1) % b.Count] != a[i])
            {
                continue;
            }

            var joined = Enumerable.Range(1, a.Count).Select(k => a[(i + k) % a.Count]).Concat(Enumerable.Range(2, b.Count - 2).Select(k => b[(at + k) % b.Count])).ToList();
            return joined.Count <= MostCorners && Enumerable.Range(0, joined.Count).All(k => Side(joined[k], joined[(k + 1) % joined.Count], joined[(k + 2) % joined.Count]) >= 0f) ? joined : null;
        }

        return null;
    }

    private static List<Vector2> Around(IReadOnlyList<Vector2> points)
    {
        var sorted = points.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        if (sorted.Count < 3)
        {
            return [];
        }

        return [.. Half(sorted), .. Half(Enumerable.Reverse(sorted))];

        static List<Vector2> Half(IEnumerable<Vector2> along)
        {
            var line = new List<Vector2>();
            foreach (var point in along)
            {
                while (line.Count > 1 && Side(line[^2], line[^1], point) <= 0f)
                {
                    line.RemoveAt(line.Count - 1);
                }

                line.Add(point);
            }

            line.RemoveAt(line.Count - 1); // the other half begins with it
            return line;
        }
    }

    private static bool Cross(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        var (one, two, three, four) = (Side(a, b, c), Side(a, b, d), Side(c, d, a), Side(c, d, b));
        return ((one > 0f) != (two > 0f) && (three > 0f) != (four > 0f)) || (one == 0f && Between(a, b, c)) || (two == 0f && Between(a, b, d));
    }

    private static bool Between(Vector2 a, Vector2 b, Vector2 at) =>
        at.X >= MathF.Min(a.X, b.X) && at.X <= MathF.Max(a.X, b.X) && at.Y >= MathF.Min(a.Y, b.Y) && at.Y <= MathF.Max(a.Y, b.Y);

    private static float Side(Vector2 a, Vector2 b, Vector2 c) => ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));

    private static float Area(IReadOnlyList<Vector2> points)
    {
        var twice = 0f;
        for (var i = 0; i < points.Count; i++)
        {
            var (a, b) = (points[i], points[(i + 1) % points.Count]);
            twice += (a.X * b.Y) - (b.X * a.Y);
        }

        return twice * 0.5f;
    }
}
