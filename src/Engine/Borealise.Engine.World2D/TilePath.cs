// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>Ways over a grid, around what is in the way (A*). <c>Agent2D</c> walks them; games on a grid can ask themselves.</summary>
public static class TilePath
{
    /// <summary>Cells looked at before it gives up.</summary>
    public const int MaxCells = 20000;

    private static readonly (int X, int Y, float Cost)[] Steps = [(1, 0, 1f), (-1, 0, 1f), (0, 1, 1f), (0, -1, 1f), (1, 1, 1.414f), (1, -1, 1.414f), (-1, 1, 1.414f), (-1, -1, 1.414f)];

    /// <summary>
    /// The cells from one to another, both included; empty when there is no way. It never cuts a corner between two walls.
    /// </summary>
    /// <param name="blocked">Whether nobody walks on a cell. It has to be so for everything outside the level, or the search runs away.</param>
    /// <param name="near">A goal nobody can reach (in a wall, behind one): go as near as possible instead.</param>
    public static List<(int X, int Y)> Find((int X, int Y) from, (int X, int Y) to, Func<int, int, bool> blocked, bool diagonal = true, bool near = false)
    {
        ArgumentNullException.ThrowIfNull(blocked);
        var before = new Dictionary<(int, int), (int X, int Y)>();
        var cost = new Dictionary<(int, int), float> { [from] = 0f };
        var done = new HashSet<(int, int)>();
        var open = new PriorityQueue<(int X, int Y), float>();
        open.Enqueue(from, 0f);
        var (nearest, left) = (from, Far(from, to));
        while (open.TryDequeue(out var at, out _) && done.Count < MaxCells)
        {
            if (!done.Add(at))
            {
                continue;
            }

            if (at == to)
            {
                return Way(from, to, before);
            }

            if (Far(at, to) is var far && far < left)
            {
                (nearest, left) = (at, far);
            }

            for (var i = 0; i < (diagonal ? 8 : 4); i++)
            {
                var (x, y, step) = Steps[i];
                var next = (X: at.X + x, Y: at.Y + y);
                if (done.Contains(next) || blocked(next.X, next.Y) || (i > 3 && (blocked(at.X + x, at.Y) || blocked(at.X, at.Y + y))))
                {
                    continue;
                }

                var all = cost[at] + step;
                if (!cost.TryGetValue(next, out var known) || all < known)
                {
                    (cost[next], before[next]) = (all, at);
                    open.Enqueue(next, all + Far(next, to));
                }
            }
        }

        return near && nearest != from ? Way(from, nearest, before) : [];
    }

    /// <summary>Whether a body of that radius gets straight from one point to another (in cells).</summary>
    public static bool IsClear(Vector2 from, Vector2 to, Func<int, int, bool> blocked, float radius = 0.3f)
    {
        ArgumentNullException.ThrowIfNull(blocked);
        var way = to - from;
        var steps = Math.Max(1, (int)MathF.Ceiling(way.Magnitude / 0.2f));
        for (var i = 0; i <= steps; i++)
        {
            var at = from + (way * ((float)i / steps));
            if (blocked((int)MathF.Floor(at.X - radius), (int)MathF.Floor(at.Y - radius)) || blocked((int)MathF.Floor(at.X + radius), (int)MathF.Floor(at.Y - radius))
                || blocked((int)MathF.Floor(at.X - radius), (int)MathF.Floor(at.Y + radius)) || blocked((int)MathF.Floor(at.X + radius), (int)MathF.Floor(at.Y + radius)))
            {
                return false;
            }
        }

        return true;
    }

    private static float Far((int X, int Y) a, (int X, int Y) b)
    {
        var (x, y) = (Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        return Math.Max(x, y) + (0.414f * Math.Min(x, y));
    }

    private static List<(int X, int Y)> Way((int X, int Y) from, (int X, int Y) to, Dictionary<(int, int), (int X, int Y)> before)
    {
        List<(int X, int Y)> way = [to];
        while (way[^1] != from)
        {
            way.Add(before[way[^1]]);
        }

        way.Reverse();
        return way;
    }
}
