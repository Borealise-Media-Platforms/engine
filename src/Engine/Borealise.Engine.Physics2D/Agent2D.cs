// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>
/// Somebody who finds the way in a level seen from above: around the walls of the tilemaps with a <see cref="TilemapCollider2D"/>, to a place, after
/// the player, from point to point. With a <see cref="Walker2D"/> it walks as that does, with a <see cref="Rigidbody2D"/> by its velocity, and
/// without either it is just moved.
/// </summary>
[ComponentId("Borealise.Engine.Agent2D")]
public sealed class Agent2D : Component, IGivesWay
{
    private bool _moved;
    private readonly List<Vector2> _way = [];
    private readonly Random _dice = new();
    private (Tilemap Map, TilemapCollider2D Collider)[] _walls = [];
    private bool _knowsWalls;
    private Vector2? _goal;
    private Vector2 _home, _stuckAt;
    private float _lookAgain, _rest, _stuck;
    private int _point;

    /// <summary>Somebody else's computer moves it (<see cref="IGivesWay"/>).</summary>
    bool IGivesWay.GivesWay { get => _moved; set => _moved = value; }

    [SerializeField]
    public AgentTask Task { get; set; }

    [SerializeField]
    public GameObject? Target { get; set; }

    /// <summary>Where <see cref="AgentTask.Patrol"/> goes: empty objects in the scene.</summary>
    [SerializeField]
    public GameObject[] Points { get; set; } = [];

    [SerializeField]
    public float Speed { get; set; } = 3f;

    /// <summary>Close enough to where it goes, or to the target.</summary>
    [SerializeField]
    public float StopDistance { get; set; } = 0.1f;

    /// <summary>How far away it notices the target; also how far it strolls.</summary>
    [SerializeField]
    public float Sight { get; set; } = 8f;

    /// <summary>It notices the target only when no wall is between them.</summary>
    [SerializeField]
    public bool NeedsToSee { get; set; }

    /// <summary>How long it rests at a point, or between strolls.</summary>
    [SerializeField]
    public float RestSeconds { get; set; } = 1f;

    /// <summary>Half its width: it does not take gaps it does not fit through straight.</summary>
    [SerializeField]
    public float Radius { get; set; } = 0.35f;

    /// <summary>The way it walks now, 1 long; zero while it stands. For its picture.</summary>
    public Vector2 Direction { get; private set; }

    public bool IsMoving => Direction != Vector2.Zero;

    /// <summary>Whether it is after its target right now.</summary>
    public bool Noticed { get; private set; }

    /// <summary>Where it still has to go through.</summary>
    public IReadOnlyList<Vector2> Way => _way;

    /// <summary>It got where <see cref="GoTo"/> or its task sent it.</summary>
    public event Action<Agent2D>? Arrived;

    /// <summary>Sends it to a place; false when there is no way there. What its task says comes after.</summary>
    public bool GoTo(Vector2 place)
    {
        if (!_knowsWalls)
        {
            FindWalls(); // sent by a script that starts before it
        }

        _goal = Look(place, near: false) ? place : null;
        return _goal is not null;
    }

    /// <summary>Stands still; its task goes on when it has one.</summary>
    public void Stop()
    {
        _goal = null;
        _way.Clear();
        Walk(Vector2.Zero);
    }

    /// <summary>The walls changed in another way than by tiles (a tilemap came or went): looks for them again.</summary>
    public void FindWalls()
    {
        _knowsWalls = true;
        _walls = [.. GameObject.Scene.FindObjectsOfType<TilemapCollider2D>().Where(c => c is { IsActiveAndEnabled: true, IsTrigger: false }).Select(c => (c.GetComponent<Tilemap>()!, c)).Where(w => w.Item1 is not null)];
    }

    public override void Start()
    {
        _home = _stuckAt = (Vector2)Transform.Position;
        FindWalls();
    }

    public override void FixedUpdate()
    {
        if (_moved)
        {
            return;
        }

        var here = (Vector2)Transform.Position;
        _rest -= Time.DeltaTime;
        _lookAgain -= Time.DeltaTime;
        if (_goal is null)
        {
            Think(here);
        }

        while (_way.Count > 0 && Vector2.Distance(here, _way[0]) < (_way.Count > 1 ? MathF.Max(0.15f, Speed * Time.DeltaTime) : MathF.Max(StopDistance, Speed * Time.DeltaTime)))
        {
            _way.RemoveAt(0);
            if (_way.Count == 0)
            {
                _goal = null;
                _rest = RestSeconds;
                Arrived?.Invoke(this);
            }
        }

        if (_way.Count > 1 && Clear(here, _way[1]))
        {
            _way.RemoveAt(0); // straight on instead of from cell to cell
        }

        Walk(_way.Count == 0 ? Vector2.Zero : (_way[0] - here).Normalized);
        Unstick(here);
    }

    private void Think(Vector2 here)
    {
        var target = Target is { IsDestroyed: false, ActiveInHierarchy: true } ? (Vector2?)Target.Transform.Position : null;
        var before = Noticed;
        Noticed = Task is AgentTask.Chase or AgentTask.Flee or AgentTask.Guard && target is { } seen && Vector2.Distance(here, seen) <= Sight && (!NeedsToSee || Sees(here, seen));
        var task = Task;
        if (task == AgentTask.Guard)
        {
            task = Noticed ? AgentTask.Chase : AgentTask.Patrol;
            if (before != Noticed)
            {
                _way.Clear();
                (_lookAgain, _rest) = (0f, Noticed ? 0f : RestSeconds); // looks around for a moment before it goes back
            }
        }

        switch (task)
        {
            case AgentTask.Chase or AgentTask.Flee when !Noticed:
                _way.Clear();
                break;
            case AgentTask.Chase when Vector2.Distance(here, target!.Value) <= StopDistance:
                _way.Clear();
                break;
            case AgentTask.Chase when _lookAgain <= 0f || _way.Count == 0:
                Look(target!.Value, near: true);
                break;
            case AgentTask.Flee when _lookAgain <= 0f || _way.Count == 0:
                var away = (here - target!.Value).Normalized;
                Look(here + ((away == Vector2.Zero ? Vector2.UnitX : away) * 4f), near: true);
                break;
            case AgentTask.Patrol when _way.Count == 0 && _rest <= 0f && Points.Length > 0:
                if (Points[_point++ % Points.Length] is { IsDestroyed: false } point)
                {
                    Look((Vector2)point.Transform.Position, near: true);
                }

                break;
            case AgentTask.Wander when _way.Count == 0 && _rest <= 0f:
                Look(_home + (new Vector2(_dice.NextSingle() - 0.5f, _dice.NextSingle() - 0.5f) * Sight), near: true);
                break;
        }
    }

    /// <summary>Looks for the way.</summary>
    private bool Look(Vector2 to, bool near)
    {
        _lookAgain = 0.4f + (_dice.NextSingle() * 0.2f); // not everybody in the same frame
        _way.Clear();
        var here = (Vector2)Transform.Position;
        if (Clear(here, to))
        {
            _way.Add(to);
            return true;
        }

        var grid = _walls.Length > 0 ? _walls[0].Map : null;
        var (from, goal) = (Cell(grid, here), Cell(grid, to));
        var (left, bottom, right, top) = (Math.Min(from.X, goal.X) - 40, Math.Min(from.Y, goal.Y) - 40, Math.Max(from.X, goal.X) + 40, Math.Max(from.Y, goal.Y) + 40);
        var taken = Taken(grid, here, (left, bottom, right, top));
        var cells = TilePath.Find(from, goal, (x, y) => (x, y) != from && (x < left || y < bottom || x > right || y > top || taken.Contains((x, y)) || (grid is not null && Wall(grid, x, y))), near: near);
        if (cells.Count == 0)
        {
            return false;
        }

        _way.AddRange(cells.Skip(1).Select(c => Middle(grid, c.X, c.Y)));
        if (cells[^1] == goal)
        {
            _way.Add(to);
        }

        return true;
    }

    // A level without tiles, of boxes only, is looked at in cells of 1.
    private static Vector2 Middle(Tilemap? grid, int x, int y) => grid is null ? new Vector2(x + 0.5f, y + 0.5f) : (grid.CellToWorld(x, y) + grid.CellToWorld(x + 1, y + 1)) * 0.5f;

    private static (int X, int Y) Cell(Tilemap? grid, Vector2 at) => grid?.WorldToCell(at) ?? ((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y));

    /// <summary>What stands around besides tiles: not itself, not its target, and not what it is in already, or it would never get out.</summary>
    private IEnumerable<Obstacle2D> Obstacles(Vector2 here)
    {
        if (GameObject.Scene.Systems.Get<PhysicsWorld2D>() is not { } world)
        {
            yield break;
        }

        foreach (var obstacle in world.Obstacles())
        {
            if (!obstacle.Owner.IsDestroyed && !PartOf(obstacle.Owner, GameObject) && !(Target is { IsDestroyed: false } target && PartOf(obstacle.Owner, target)) && obstacle.Distance(here) > 0f)
            {
                yield return obstacle;
            }
        }
    }

    private static bool PartOf(GameObject part, GameObject whole)
    {
        for (var at = part.Transform; at is not null; at = at.Parent)
        {
            if (at == whole.Transform)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The cells where it would touch a door, a crate or a pillar.</summary>
    private HashSet<(int X, int Y)> Taken(Tilemap? grid, Vector2 here, (int Left, int Bottom, int Right, int Top) area)
    {
        var taken = new HashSet<(int X, int Y)>();
        var one = Vector2.Abs(Middle(grid, 1, 1) - Middle(grid, 0, 0));
        var atLeast = MathF.Max(0f, (MathF.Max(one.X, one.Y) * 0.5f) - Radius + 0.01f);
        foreach (var obstacle in Obstacles(here))
        {
            var reach = obstacle.Reach + atLeast + Radius;
            var (a, b) = (Cell(grid, obstacle.Center - new Vector2(reach, reach)), Cell(grid, obstacle.Center + new Vector2(reach, reach)));
            for (var x = Math.Max(area.Left, Math.Min(a.X, b.X)); x <= Math.Min(area.Right, Math.Max(a.X, b.X)); x++)
            {
                for (var y = Math.Max(area.Bottom, Math.Min(a.Y, b.Y)); y <= Math.Min(area.Top, Math.Max(a.Y, b.Y)); y++)
                {
                    if (obstacle.Distance(Middle(grid, x, y), atLeast) < Radius)
                    {
                        taken.Add((x, y));
                    }
                }
            }
        }

        return taken;
    }

    private static bool IsFull((Tilemap Map, TilemapCollider2D Collider) wall, int x, int y) =>
        wall.Map.GetTile(x, y) is >= 0 and var tile && !wall.Collider.IgnoredTiles.Contains(tile) && wall.Map.Tiles.Info(tile).Shape == TileShape.Full;

    /// <summary>Whether it cannot stand in the middle of a cell. Round a tile with a shape of its own there may be room enough.</summary>
    private bool IsSolid((Tilemap Map, TilemapCollider2D Collider) wall, int x, int y)
    {
        if (wall.Map.GetTile(x, y) < 0 || IsFull(wall, x, y))
        {
            return wall.Map.GetTile(x, y) >= 0;
        }

        var middle = new Vector2(0.5f, 0.5f);
        return wall.Collider.ShapesAt(x, y).Any(s => Touches(s, middle, middle, Radius / MathF.Max(0.001f, MathF.Abs(wall.Map.CellToWorld(1, 0).X - wall.Map.CellToWorld(0, 0).X))));
    }

    /// <summary>Whether something that thick touches a shape on its straight way between two points.</summary>
    private static bool Touches(IReadOnlyList<Vector2> shape, Vector2 from, Vector2 to, float radius)
    {
        var (inside, near) = (shape.Count > 0, false);
        for (var i = 0; i < shape.Count && !near; i++)
        {
            var (a, b) = (shape[i], shape[(i + 1) % shape.Count]);
            near = MathF.Min(MathF.Min(Off(a, from, to), Off(b, from, to)), MathF.Min(Off(from, a, b), Off(to, a, b))) < radius
                || (Side(a, b, from) * Side(a, b, to) < 0f && Side(from, to, a) * Side(from, to, b) < 0f);
        }

        if (near || !inside)
        {
            return near;
        }

        // It crosses no side: all of the way is inside, or none.
        inside = false;
        for (var i = 0; i < shape.Count; i++)
        {
            var (a, b) = (shape[i], shape[(i + 1) % shape.Count]);
            if (a.Y > from.Y != b.Y > from.Y && from.X < a.X + ((from.Y - a.Y) / (b.Y - a.Y) * (b.X - a.X)))
            {
                inside = !inside;
            }
        }

        return inside;
    }

    private static float Side(Vector2 a, Vector2 b, Vector2 c) => ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));

    /// <summary>How far a point is from a line between two others.</summary>
    private static float Off(Vector2 point, Vector2 a, Vector2 b)
    {
        var way = b - a;
        var along = way == Vector2.Zero ? 0f : Math.Clamp((((point.X - a.X) * way.X) + ((point.Y - a.Y) * way.Y)) / way.SqrMagnitude, 0f, 1f);
        return Vector2.Distance(point, a + (way * along));
    }

    private bool Wall(Tilemap grid, int x, int y)
    {
        if (IsSolid(_walls[0], x, y))
        {
            return true;
        }

        for (var i = 1; i < _walls.Length; i++)
        {
            var (otherX, otherY) = _walls[i].Map.WorldToCell(Middle(grid, x, y));
            if (IsSolid(_walls[i], otherX, otherY))
            {
                return true;
            }
        }

        return false;
    }

    private bool Clear(Vector2 from, Vector2 to) => PastTiles(from, to, Radius) && Obstacles(from).All(o => o.IsClear(from, to, Radius * 0.95f));

    private bool Sees(Vector2 from, Vector2 to) => PastTiles(from, to, 0.05f) && Obstacles(from).All(o => o.Loose || o.IsClear(from, to, 0.05f));

    private bool PastTiles(Vector2 from, Vector2 to, float radius)
    {
        foreach (var wall in _walls)
        {
            var corner = wall.Map.CellToWorld(0, 0);
            var size = wall.Map.CellToWorld(1, 1) - corner; // with the object's scale
            var (a, b, thick) = ((from - corner) / size, (to - corner) / size, radius / MathF.Max(size.X, 0.001f));
            if (!TilePath.IsClear(a, b, (x, y) => IsFull(wall, x, y), thick))
            {
                return false;
            }

            if (wall.Map.Tiles.IsAllFull)
            {
                continue;
            }

            var (low, high) = (Vector2.Min(a, b), Vector2.Max(a, b));
            for (var y = (int)MathF.Floor(low.Y - thick); y <= (int)MathF.Floor(high.Y + thick); y++)
            {
                for (var x = (int)MathF.Floor(low.X - thick); x <= (int)MathF.Floor(high.X + thick); x++)
                {
                    var cell = new Vector2(x, y);
                    if (wall.Map.GetTile(x, y) >= 0 && !IsFull(wall, x, y) && wall.Collider.ShapesAt(x, y).Any(s => Touches(s, a - cell, b - cell, thick)))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    private void Walk(Vector2 direction)
    {
        Direction = direction;
        if (GetComponent<Walker2D>() is { } walker)
        {
            (walker.UsesControls, walker.Runs, walker.WalkSpeed, walker.Direction) = (false, false, Speed, direction);
        }
        else if (GetComponent<Rigidbody2D>() is { } body)
        {
            body.Velocity = direction * Speed;
        }
        else if (direction != Vector2.Zero)
        {
            Transform.Position += (Vector3)(direction * MathF.Min(Speed * Time.DeltaTime, Vector2.Distance((Vector2)Transform.Position, _way[0])));
        }
    }

    /// <summary>Somebody else, or a corner, is in the way: after a moment it looks for another one.</summary>
    private void Unstick(Vector2 here)
    {
        _stuck = IsMoving && Vector2.Distance(here, _stuckAt) < 0.05f ? _stuck + Time.DeltaTime : 0f;
        if (_stuck == 0f)
        {
            _stuckAt = here;
        }
        else if (_stuck > 0.6f)
        {
            _stuck = 0f;
            if (_goal is { } goal)
            {
                Look(goal, near: true);
            }
            else
            {
                _way.Clear();
                _lookAgain = 0f;
            }
        }
    }
}

/// <summary>Travels to a place and back, and carries who stands on it. Needs a <see cref="Rigidbody2D"/> that is kinematic.</summary>
[ComponentId("Borealise.Engine.MovingPlatform2D")]
public sealed class MovingPlatform2D : Component, IGivesWay
{
    private bool _moved;
    private Vector2 _from, _to;
    private float _rest;

    /// <summary>Somebody else's computer moves it (<see cref="IGivesWay"/>).</summary>
    bool IGivesWay.GivesWay { get => _moved; set => _moved = value; }

    /// <summary>How far away the other end is.</summary>
    [SerializeField]
    public Vector2 Travel { get; set; } = new(4f, 0f);

    [SerializeField]
    public float Speed { get; set; } = 2f;

    /// <summary>How long it waits at both ends.</summary>
    [SerializeField]
    public float RestSeconds { get; set; }

    public override void Start()
    {
        _from = (Vector2)Transform.Position;
        _to = _from + Travel;
    }

    public override void FixedUpdate()
    {
        if (_moved || GetComponent<Rigidbody2D>() is not { } body)
        {
            return;
        }

        _rest -= Time.DeltaTime;
        var way = _to - (Vector2)Transform.Position;
        if (way.Magnitude < Speed * Time.DeltaTime)
        {
            (_from, _to) = (_to, _from);
            _rest = RestSeconds;
            way = _to - (Vector2)Transform.Position;
        }

        body.Velocity = _rest > 0f ? Vector2.Zero : way.Normalized * Speed;
    }
}
