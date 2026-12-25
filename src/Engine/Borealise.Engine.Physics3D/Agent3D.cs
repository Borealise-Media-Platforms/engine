// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine;

/// <summary>
/// Somebody who finds the way in 3D: up stairs and slopes, over bridges and through doors, around what stands still. Nothing has to be
/// prepared, it feels the level with rays as it looks for the way and remembers what it found. With a <see cref="Walker3D"/> beside it that
/// one walks, else it moves by its <see cref="CharacterController"/>, or is just moved. Its origin is between its feet.
/// </summary>
[ComponentId("Borealise.Engine.Agent3D")]
public sealed class Agent3D : Component, IGivesWay
{
    private bool _moved;
    private const int StepsAtOnce = 120;
    private readonly List<Vector3> _way = [];
    private readonly Random _dice = new();
    private WayMap3D? _map;
    private WaySearch3D? _search;
    private Vector3? _goal;
    private Vector3 _home, _stuckAt;
    private float _lookAgain, _rest, _stuck, _fall;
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
    public float StopDistance { get; set; } = 0.4f;

    /// <summary>How far away it notices the target; also how far it strolls.</summary>
    [SerializeField]
    public float Sight { get; set; } = 10f;

    /// <summary>It notices the target only when no wall is between them.</summary>
    [SerializeField]
    public bool NeedsToSee { get; set; } = true;

    /// <summary>How long it rests at a point, or between strolls.</summary>
    [SerializeField]
    public float RestSeconds { get; set; } = 1f;

    /// <summary>Half its width.</summary>
    [SerializeField]
    public float Radius { get; set; } = 0.4f;

    /// <summary>How high a step it climbs.</summary>
    [SerializeField]
    public float StepHeight { get; set; } = 0.35f;

    /// <summary>How far down it dares to drop.</summary>
    [SerializeField]
    public float DropHeight { get; set; } = 0.6f;

    /// <summary>The way it walks now, 1 long; zero while it stands.</summary>
    public Vector3 Direction { get; private set; }

    public bool IsMoving => Direction != Vector3.Zero;

    /// <summary>Whether it is after its target right now.</summary>
    public bool Noticed { get; private set; }

    /// <summary>Whether it is still looking for the way: a long one takes a few frames.</summary>
    public bool IsLooking => _search is not null;

    /// <summary>Where it still has to go through.</summary>
    public IReadOnlyList<Vector3> Way => _way;

    /// <summary>It got where <see cref="GoTo"/> or its task sent it.</summary>
    public event Action<Agent3D>? Arrived;

    /// <summary>There is no way to where <see cref="GoTo"/> sent it.</summary>
    public event Action<Agent3D>? NoWay;

    /// <summary>Sends it to a place. What its task says comes after.</summary>
    public void GoTo(Vector3 place)
    {
        _goal = place;
        _way.Clear();
        Look(place, near: false);
    }

    /// <summary>Stands still; its task goes on when it has one.</summary>
    public void Stop()
    {
        (_goal, _search) = (null, null);
        _way.Clear();
    }

    /// <summary>Something that stands still came or went, such as a door: all agents of the scene feel their way again.</summary>
    public static void WorldChanged() => WayMap3D.Forget(SceneManager.ActiveScene);

    public override void Start() => _home = _stuckAt = Transform.Position;

    public override void FixedUpdate()
    {
        if (_moved)
        {
            return;
        }

        var here = Transform.Position;
        (_rest, _lookAgain) = (_rest - Time.DeltaTime, _lookAgain - Time.DeltaTime);
        if (_goal is null)
        {
            Think(here);
        }

        GoOnLooking();
        while (_way.Count > 0 && IsAt(here, _way[0], _way.Count > 1 ? MathF.Max(0.2f, Speed * Time.DeltaTime) : MathF.Max(StopDistance, Speed * Time.DeltaTime)))
        {
            _way.RemoveAt(0);
            if (_way.Count == 0)
            {
                (_goal, _rest) = (null, RestSeconds);
                Arrived?.Invoke(this);
            }
        }

        Walk(_way.Count == 0 ? Vector3.Zero : Flat(_way[0] - here).Normalized);
        Unstick(here);
    }

    private static Vector3 Flat(Vector3 way) => new(way.X, 0f, way.Z);

    /// <summary>On the right floor too, not only above or below it.</summary>
    private static bool IsAt(Vector3 here, Vector3 place, float distance) => Flat(place - here).Magnitude < distance && MathF.Abs(place.Y - here.Y) < 1.2f;

    private void Think(Vector3 here)
    {
        var target = Target is { IsDestroyed: false, ActiveInHierarchy: true } ? (Vector3?)Target.Transform.Position : null;
        var before = Noticed;
        Noticed = Task is AgentTask.Chase or AgentTask.Flee or AgentTask.Guard && target is { } seen && Vector3.Distance(here, seen) <= Sight && (!NeedsToSee || Sees(here, seen));
        var task = Task;
        if (task == AgentTask.Guard)
        {
            task = Noticed ? AgentTask.Chase : AgentTask.Patrol;
            if (before != Noticed)
            {
                _way.Clear();
                (_lookAgain, _rest) = (0f, Noticed ? 0f : RestSeconds); // looks around for a moment before it goes back
                _search = null;
            }
        }

        switch (task)
        {
            case AgentTask.Chase or AgentTask.Flee when !Noticed:
                _way.Clear();
                _search = null;
                break;
            case AgentTask.Chase when IsAt(here, target!.Value, StopDistance):
                _way.Clear();
                _search = null;
                break;
            case AgentTask.Chase when _lookAgain <= 0f && _search is null:
                Look(target!.Value, near: true);
                break;
            case AgentTask.Flee when _lookAgain <= 0f && _search is null:
                var away = Flat(here - target!.Value).Normalized;
                Look(here + ((away == Vector3.Zero ? Vector3.Right : away) * 5f), near: true);
                break;
            case AgentTask.Patrol when _way.Count == 0 && _search is null && _rest <= 0f && Points.Length > 0:
                if (Points[_point++ % Points.Length] is { IsDestroyed: false } point)
                {
                    Look(point.Transform.Position, near: true);
                }

                break;
            case AgentTask.Wander when _way.Count == 0 && _search is null && _rest <= 0f:
                Look(_home + (new Vector3(_dice.NextSingle() - 0.5f, 0f, _dice.NextSingle() - 0.5f) * Sight), near: true);
                break;
        }
    }

    private bool Sees(Vector3 here, Vector3 there)
    {
        var (from, to) = (here + (Vector3.Up * 1.3f), there + (Vector3.Up * 1.2f));
        return Ground.Ray(GameObject.Scene, from, (to - from).Normalized, Vector3.Distance(from, to)) is null;
    }

    private void Look(Vector3 to, bool near)
    {
        _lookAgain = 0.4f + (_dice.NextSingle() * 0.2f); // not everybody in the same frame
        _map = WayMap3D.For(GameObject.Scene, new WaySize(Radius, StepHeight, DropHeight));
        _search = new WaySearch3D(_map, Transform.Position, to, near);
    }

    private void GoOnLooking()
    {
        if (_search is not { } search || !search.GoOn(StepsAtOnce))
        {
            return;
        }

        _search = null;
        _way.Clear();
        _way.AddRange(search.Way);
        if (_way.Count == 0)
        {
            _rest = RestSeconds;
            if (_goal is not null)
            {
                _goal = null;
                NoWay?.Invoke(this);
            }
        }
    }

    private void Walk(Vector3 direction)
    {
        Direction = direction;
        if (GetComponent<Walker3D>() is { } walker)
        {
            (walker.UsesControls, walker.Speed, walker.Direction) = (false, Speed, direction);
            return;
        }

        var step = Time.DeltaTime;
        if (GetComponent<CharacterController>() is { } body)
        {
            _fall = body.IsGrounded ? -2f : _fall - (20f * step);
            body.Move(((direction * Speed) + new Vector3(0f, _fall, 0f)) * step);
        }
        else if (direction != Vector3.Zero)
        {
            var left = _way[0] - Transform.Position;
            Transform.Position += left * MathF.Min(1f, Speed * step / MathF.Max(Flat(left).Magnitude, 0.001f));
        }

        if (direction != Vector3.Zero)
        {
            Transform.Rotation = Quaternion.RotateTowards(Transform.Rotation, Quaternion.LookRotation(direction), 540f * step);
        }
    }

    /// <summary>Somebody else is in the way: after a moment it looks for another one.</summary>
    private void Unstick(Vector3 here)
    {
        _stuck = IsMoving && Vector3.Distance(here, _stuckAt) < 0.1f ? _stuck + Time.DeltaTime : 0f;
        if (_stuck == 0f)
        {
            _stuckAt = here;
        }
        else if (_stuck > 0.8f)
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
