// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine;

/// <summary>Who wants to pass: agents of one size share what they found.</summary>
internal readonly record struct WaySize(float Radius, float Step, float Drop);

/// <summary>
/// Where somebody of a size can stand and go in a scene, on a grid of half meters with as many floors as there are. It is felt with rays where
/// somebody looks for the way and remembered: what stands still does not change, or <see cref="Agent3D.WorldChanged"/> says so.
/// </summary>
internal sealed class WayMap3D(Scene scene, WaySize size)
{
    public const float Cell = 0.5f;
    private const float Steepest = 0.7f; // cosine: 45 degrees
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Scene, Dictionary<WaySize, WayMap3D>> Maps = [];
    private readonly Dictionary<Spot, (Spot To, float Cost)[]> _ways = [];
    private readonly Dictionary<Spot, float> _heights = [];

    /// <summary>A place to stand: the cell, and the height in quarter meters.</summary>
    public readonly record struct Spot(int X, int Z, int Level);

    public static WayMap3D For(Scene scene, WaySize size)
    {
        var maps = Maps.GetOrCreateValue(scene);
        return maps.TryGetValue(size, out var map) ? map : maps[size] = new WayMap3D(scene, size);
    }

    public static void Forget(Scene scene) => Maps.Remove(scene);

    public Vector3 Place(Spot spot) => new((spot.X + 0.5f) * Cell, _heights[spot], (spot.Z + 0.5f) * Cell);

    /// <summary>The spot under a place, or the nearest one around it: one that can be walked to, not right against a wall, when it is a goal.</summary>
    public Spot? Under(Vector3 place, bool goal = false)
    {
        var (x, z) = ((int)MathF.Floor(place.X / Cell), (int)MathF.Floor(place.Z / Cell));
        for (var ring = 0; ring <= 3; ring++)
        {
            Spot? best = null;
            for (var dx = -ring; dx <= ring; dx++)
            {
                for (var dz = -ring; dz <= ring; dz++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) == ring && Stand(x + dx, z + dz, place.Y + MathF.Max(size.Step, 0.3f), MathF.Max(size.Step, 0.3f) + 3f) is { } spot
                        && (!goal || From(spot).Any(w => From(w.To).Any(back => back.To == spot)))
                        && (best is not { } known || Vector3.Distance(Place(spot), place) < Vector3.Distance(Place(known), place)))
                    {
                        best = spot;
                    }
                }
            }

            if (best is not null)
            {
                return best;
            }
        }

        return null;
    }

    public (Spot To, float Cost)[] From(Spot spot)
    {
        if (_ways.TryGetValue(spot, out var known))
        {
            return known;
        }

        var here = Place(spot);
        var found = new List<(Spot, float)>(8);
        var around = new List<Spot>(8);
        var (low, high) = (here.Y, here.Y);
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dz = -1; dz <= 1; dz++)
            {
                if ((dx, dz) != (0, 0) && Stand(spot.X + dx, spot.Z + dz, here.Y + size.Step + Rise, size.Step + Rise + size.Drop) is { } to)
                {
                    around.Add(to);
                    (low, high) = (MathF.Min(low, _heights[to]), MathF.Max(high, _heights[to]));
                }
            }
        }

        // In the open nothing is higher than a step anywhere around: no need to feel for walls in every direction.
        var reach = Cell + (size.Radius * 2f) + 0.05f;
        var open = high - here.Y <= size.Step
            && PhysicsWorld3D.For(scene).IsEmpty(new Vector3(here.X - reach, low + size.Step + 0.05f, here.Z - reach), new Vector3(here.X + reach, high + 1.25f, here.Z + reach));
        foreach (var to in around)
        {
            if (open || Passes(here, Place(to)))
            {
                found.Add((to, Vector3.Distance(here, Place(to))));
            }
        }

        return _ways[spot] = [.. found];
    }

    /// <summary>Straight from one place to another, with ground all the way.</summary>
    public bool IsClear(Vector3 from, Vector3 to)
    {
        var way = new Vector3(to.X - from.X, 0f, to.Z - from.Z);
        var steps = (int)MathF.Ceiling(way.Magnitude / (Cell * 0.6f));
        var here = from;
        for (var i = 1; i <= steps; i++)
        {
            var next = from + (way * ((float)i / steps));
            if (Floor(new Vector3(next.X, here.Y + size.Step + Rise, next.Z), size.Step + Rise + size.Drop) is not { } height)
            {
                return false;
            }

            next = next with { Y = height };
            if (!Passes(here, next))
            {
                return false;
            }

            here = next;
        }

        return MathF.Abs(here.Y - to.Y) < 0.6f;
    }

    /// <summary>On a slope the next cell is higher than a step without being one.</summary>
    private static float Rise => Cell * 0.75f;

    private Spot? Stand(int x, int z, float from, float depth)
    {
        var middle = new Vector3((x + 0.5f) * Cell, from, (z + 0.5f) * Cell);
        if (Floor(middle, depth) is not { } height)
        {
            return null;
        }

        var spot = new Spot(x, z, (int)MathF.Round(height * 4f));
        _heights.TryAdd(spot, height);
        return spot;
    }

    private float? Floor(Vector3 from, float depth) =>
        Ground.Ray(scene, from, Vector3.Down, depth) is { } hit && hit.Normal.Y >= Steepest ? hit.Point.Y : null;

    /// <summary>No wall between two places next to each other, at the knees and at the chest, as wide as somebody is.</summary>
    private bool Passes(Vector3 from, Vector3 to)
    {
        var way = to - from;
        var flat = new Vector3(way.X, 0f, way.Z);
        if (flat == Vector3.Zero)
        {
            return true;
        }

        // Higher than a step at once: a wall. A slope rises between, so half way it is half as high.
        if (way.Y > size.Step && !(Floor(((from + to) * 0.5f) + (Vector3.Up * (size.Step + 0.05f)), size.Step + way.Y) is { } half && half - from.Y > way.Y * 0.25f && half - from.Y < way.Y * 0.75f))
        {
            return false;
        }

        var (length, side) = (flat.Magnitude, Vector3.Cross(flat.Normalized, Vector3.Up) * size.Radius);
        var ahead = way * ((length + size.Radius) / length);
        foreach (var height in (ReadOnlySpan<float>)[size.Step + 0.1f, 1.2f])
        {
            foreach (var beside in (ReadOnlySpan<float>)[-1f, 0f, 1f])
            {
                var start = from + (side * beside) + (Vector3.Up * height);
                // Beside the goal too: a ray that starts in a wall does not see it.
                if (beside != 0f && Ground.Ray(scene, to + (Vector3.Up * height), (side * beside).Normalized, size.Radius) is not null)
                {
                    return false;
                }

                if (Ground.Ray(scene, start, (beside == 0f ? ahead : way).Normalized, (beside == 0f ? ahead : way).Magnitude) is not null)
                {
                    return false;
                }
            }
        }

        return true;
    }
}

/// <summary>One look for the way (A*), a few steps at a time so that a long one does not hold up a frame.</summary>
internal sealed class WaySearch3D
{
    private const int MostSpots = 30000;
    private const double MostMilliseconds = 2; // a slow computer, or a browser, looks a few frames longer instead of stopping the game
    private const float Straight = 1.25f; // rather towards the goal than every way there is: a little longer, found much sooner
    private readonly PriorityQueue<WayMap3D.Spot, float> _open = new();
    private readonly Dictionary<WayMap3D.Spot, (WayMap3D.Spot? From, float Cost)> _seen = [];
    private readonly HashSet<WayMap3D.Spot> _done = [];
    private readonly WayMap3D _map;
    private readonly Vector3 _from, _to;
    private readonly bool _near;
    private readonly WayMap3D.Spot? _goal;
    private WayMap3D.Spot? _nearest;
    private float _nearestLeft = float.MaxValue;

    public WaySearch3D(WayMap3D map, Vector3 from, Vector3 to, bool near)
    {
        (_map, _from, _to, _near) = (map, from, to, near);
        _goal = map.Under(to, goal: true) ?? map.Under(to);
        if (map.Under(from) is { } start && (_goal is not null || near))
        {
            _seen[start] = (null, 0f);
            _open.Enqueue(start, Left(start));
        }
    }

    /// <summary>The way when there is one, without the place it starts at.</summary>
    public List<Vector3> Way { get; } = [];

    /// <summary>Looks on for a while, no longer than <see cref="MostMilliseconds"/>; true when it is done.</summary>
    public bool GoOn(int spots)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        for (var i = 0; i < spots; i++)
        {
            if (i > 0 && System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds > MostMilliseconds)
            {
                return false;
            }

            if (_done.Count >= MostSpots || !_open.TryDequeue(out var spot, out _))
            {
                if (_near && _nearest is { } nearest)
                {
                    Trace(nearest, reached: false);
                }

                return true;
            }

            if (!_done.Add(spot))
            {
                continue;
            }

            if (spot == _goal)
            {
                Trace(spot, reached: true);
                return true;
            }

            if (Left(spot) is var left && left < _nearestLeft)
            {
                (_nearest, _nearestLeft) = (spot, left);
            }

            var cost = _seen[spot].Cost;
            foreach (var (to, more) in _map.From(spot))
            {
                if (!_seen.TryGetValue(to, out var known) || cost + more < known.Cost - 0.001f)
                {
                    _seen[to] = (spot, cost + more);
                    _open.Enqueue(to, cost + more + (Left(to) * Straight));
                }
            }
        }

        return false;
    }

    private float Left(WayMap3D.Spot spot) => Vector3.Distance(_map.Place(spot), _goal is { } goal ? _map.Place(goal) : _to);

    private void Trace(WayMap3D.Spot last, bool reached)
    {
        var places = new List<Vector3>();
        for (WayMap3D.Spot? spot = last; spot is { } at; spot = _seen[at].From)
        {
            places.Add(_map.Place(at));
        }

        places.Reverse();
        if (reached && _map.IsClear(places[^1], _to))
        {
            places.Add(_to);
        }

        // Straight on where there is room, instead of from cell to cell.
        var here = _from;
        for (var i = 0; i < places.Count;)
        {
            var next = i;
            for (var far = Math.Min(places.Count - 1, i + 24); far > i; far = i + ((far - i) / 2))
            {
                if (_map.IsClear(here, places[far]))
                {
                    next = far;
                    break;
                }
            }

            here = places[next];
            Way.Add(here);
            i = next + 1;
        }
    }
}
