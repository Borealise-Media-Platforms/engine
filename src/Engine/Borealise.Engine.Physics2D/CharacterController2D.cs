// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>What a <see cref="CharacterController2D"/> touched when it was moved.</summary>
[Flags]
public enum CharacterCollision2D
{
    None = 0,

    /// <summary>It stands on something, or seen from above: it met something below it.</summary>
    Below = 1,
    Above = 2,
    Left = 4,
    Right = 8,
    Sides = Left | Right,
}

/// <summary>
/// Moves an object by a script and not by forces, and keeps it out of walls: it follows slopes, takes steps, is carried by platforms and does
/// not catch where two tiles meet. Its shape and its layer are those of the <see cref="CapsuleCollider2D"/> beside it. Call <see cref="Move"/>
/// from FixedUpdate; <see cref="Walker2D"/> does all that for somebody who walks and jumps. It gets a kinematic <see cref="Rigidbody2D"/> when
/// the scene starts, so triggers notice it.
/// </summary>
[ComponentId("Borealise.Engine.CharacterController2D")]
[RequireComponent(typeof(CapsuleCollider2D))]
public sealed class CharacterController2D : Component, IGivesWay
{
    private const float Skin = 0.015f; // kept free around it: a cast that starts in something sees nothing of it
    private const float Edge = 0.03f;
    private bool _moved;
    private float _slopeLimit = 50f;
    private float _stepOffset = 0.25f;
    private float _pushForce;
    private float _dropsFor;
    private int _carriedIn = -1;
    private float _squeezed; // seconds in which it is not told again
    private bool _isNew = true;

    /// <summary>Somebody else's computer moves it (<see cref="IGivesWay"/>).</summary>
    bool IGivesWay.GivesWay { get => _moved; set => _moved = value; }

    /// <summary>The steepest ground it walks on, in degrees. It slides down what is steeper.</summary>
    [SerializeField]
    [Range(0, 89)]
    public float SlopeLimit { get => _slopeLimit; set => _slopeLimit = Math.Clamp(value, 0f, 89f); }

    /// <summary>The highest step it walks up, and down without falling, in units.</summary>
    [SerializeField]
    public float StepOffset { get => _stepOffset; set => _stepOffset = Math.Max(0f, value); }

    /// <summary>How hard it pushes loose bodies it walks into, in newtons. 0: they stop it like a wall.</summary>
    [SerializeField]
    public float PushForce { get => _pushForce; set => _pushForce = Math.Max(0f, value); }

    /// <summary>It stood on something after the last <see cref="Move"/>.</summary>
    public bool IsGrounded { get; private set; }

    /// <summary>Straight out of the ground; up while there is none.</summary>
    public Vector2 GroundNormal { get; private set; } = Vector2.Up;

    /// <summary>What it stands on.</summary>
    public Collider2D? Ground { get; private set; }

    /// <summary>How fast what it stands on goes. It is carried along by itself.</summary>
    public Vector2 GroundVelocity { get; private set; }

    /// <summary>What the last move touched.</summary>
    public CharacterCollision2D Collisions { get; private set; }

    /// <summary>It pushed a loose body in the last move.</summary>
    public bool IsPushing { get; private set; }

    /// <summary>A door or a platform squeezes it against something, and there is no way out. Told once each time.</summary>
    public event Action? Squeezed;

    internal bool PassesPlatforms => _dropsFor > 0f || Climbs;

    /// <summary>On a ladder it goes through platforms.</summary>
    internal bool Climbs { get; set; }

    internal CapsuleCollider2D? Capsule => GetComponent<CapsuleCollider2D>() is { IsActiveAndEnabled: true } capsule ? capsule : null;

    /// <summary>The lowest point of its capsule.</summary>
    internal float Feet => Capsule?.Around((Vector2)Transform.Position) is var (a, b, radius) ? MathF.Min(a.Y, b.Y) - radius : Transform.Position.Y;

    public override void Awake()
    {
        if (GetComponent<CapsuleCollider2D>() is null)
        {
            GameObject.AddComponent<CapsuleCollider2D>();
        }

        var body = GetComponent<Rigidbody2D>() ?? GameObject.AddComponent<Rigidbody2D>();
        body.BodyType = RigidbodyType2D.Kinematic; // forces would pull at it as well
    }

    public override void OnDisable() => LoseGround();

    /// <summary>Falls through the platforms that hold from one side only (<see cref="Collider2D.OneWay"/>) for that long.</summary>
    public void DropThrough(float seconds = 0.2f) => _dropsFor = seconds;

    /// <summary>
    /// Moves it, seen from the side: sideways along the ground, then up or down. Going down it stays on slopes and steps. Returns what it touched.
    /// </summary>
    /// <param name="motion">In units, not per second: <c>velocity * Time.DeltaTime</c>.</param>
    public CharacterCollision2D Move(Vector2 motion)
    {
        if (Begin() is not var (world, capsule, at))
        {
            return CharacterCollision2D.None;
        }

        var (stood, normal) = ((IsGrounded || _isNew) && motion.Y <= 0f, GroundNormal); // placed a little above the ground it starts on it
        _isNew = false;
        LoseGround();
        at = Along(world, capsule, at, motion.X, stood, normal);
        at = motion.Y > 0f ? Rise(world, capsule, at, motion.Y) : Fall(world, capsule, at, -motion.Y, stood);
        return End(world, capsule, at);
    }

    /// <summary>Moves it, seen from above: there is no ground, and it slides along what is in its way. Returns what it touched.</summary>
    /// <param name="motion">In units, not per second.</param>
    public CharacterCollision2D Slide(Vector2 motion)
    {
        if (Begin() is not var (world, capsule, at))
        {
            return CharacterCollision2D.None;
        }

        LoseGround();
        return End(world, capsule, Glide(world, capsule, at, motion, pushes: true));
    }

    private (PhysicsWorld2D World, CapsuleCollider2D Capsule, Vector2 At)? Begin()
    {
        (Collisions, IsPushing) = (CharacterCollision2D.None, false);
        if (_moved || !IsActiveAndEnabled || Capsule is not { } capsule)
        {
            return null;
        }

        var world = PhysicsWorld2D.For(GameObject.Scene);
        var at = (Vector2)Transform.Position;
        var deep = 0f;
        for (var i = 0; i < 3; i++)
        {
            var way = world.WayOut(this, capsule, at, Skin * 1.5f, out deep);
            if (deep <= 0f)
            {
                break;
            }

            at += i < 2 ? way : Vector2.Zero; // out of one thing and into another, twice: that is all there is
        }

        _squeezed -= Time.DeltaTime;
        if (deep > capsule.Around(at).Radius * 0.15f)
        {
            var isNew = _squeezed <= 0f;
            _squeezed = 0.5f;
            if (isNew)
            {
                Squeezed?.Invoke();
            }
        }

        return (world, capsule, at);
    }

    private CharacterCollision2D End(PhysicsWorld2D world, CapsuleCollider2D capsule, Vector2 at)
    {
        var step = Time.DeltaTime;
        if (_carriedIn != world.StepNumber)
        {
            // Last, for what carries it moves only after this: then both have gone the same way.
            _carriedIn = world.StepNumber;
            _dropsFor -= step;
            if (Ground is { } ground)
            {
                GroundVelocity = world.SpeedOf(ground, at, step);
                var way = GroundVelocity * step;
                foreach (var part in (ReadOnlySpan<Vector2>)[new(0f, way.Y), new(way.X, 0f)])
                {
                    at += world.Sweep(this, capsule, at, part, ground) is { } met ? part.Normalized * Before(met, part.Normalized) : part;
                }
            }
        }

        Transform.Position = new Vector3(at, Transform.Position.Z);
        return Collisions;
    }

    private void LoseGround() => (IsGrounded, Ground, GroundNormal, GroundVelocity) = (false, null, Vector2.Up, Vector2.Zero);

    private void Stand(PhysicsWorld2D.Met on, Vector2 normal)
    {
        (IsGrounded, Ground, GroundNormal) = (true, on.Collider, normal);
        Collisions |= CharacterCollision2D.Below;
    }

    private Vector2 Along(PhysicsWorld2D world, CapsuleCollider2D capsule, Vector2 at, float distance, bool stood, Vector2 ground)
    {
        var (side, left) = (MathF.Sign(distance), MathF.Abs(distance));
        var way = stood ? Up(ground, side) : new Vector2(side, 0f);
        for (var i = 0; i < 4 && left > 1e-5f; i++)
        {
            if (world.Sweep(this, capsule, at, way * (left + Skin)) is not { } met)
            {
                return at + (way * left);
            }

            var gets = MathF.Min(Before(met, way), left);
            at += way * gets;
            left -= gets;
            if (Walkable(met.Normal))
            {
                way = Up(met.Normal, side);
                continue;
            }

            if (left <= 1e-5f)
            {
                break;
            }

            if (stood && Step(world, capsule, at, side, left) is { } higher)
            {
                return higher;
            }

            Hit(met, new Vector2(side, 0f), distance);
            break;
        }

        return at;
    }

    /// <summary>Up a step: over it, forward and down on it.</summary>
    private Vector2? Step(PhysicsWorld2D world, CapsuleCollider2D capsule, Vector2 at, int side, float distance)
    {
        if (_stepOffset <= 0f)
        {
            return null;
        }

        var up = _stepOffset + Skin;
        up = world.Sweep(this, capsule, at, new Vector2(0f, up)) is { } head ? Before(head, Vector2.Up) : up;
        var over = at + new Vector2(0f, up);
        var forward = new Vector2(side, 0f);
        var gets = world.Sweep(this, capsule, over, forward * (distance + Skin)) is { } wall ? MathF.Min(Before(wall, forward), distance) : distance;
        if (gets < distance * 0.1f)
        {
            return null;
        }

        over += forward * gets;
        var (a, b, radius) = capsule.Around(at);
        return world.Sweep(this, capsule, over, new Vector2(0f, -up - Skin)) is { } floor && floor.Point.Y - (MathF.Min(a.Y, b.Y) - radius) <= _stepOffset + (2f * Skin) && Surface(world, capsule, over, floor) is not null
            ? over + new Vector2(0f, -Before(floor, Vector2.Down))
            : null;
    }

    private Vector2 Rise(PhysicsWorld2D world, CapsuleCollider2D capsule, Vector2 at, float distance) => Glide(world, capsule, at, new Vector2(0f, distance), pushes: false);

    private Vector2 Fall(PhysicsWorld2D world, CapsuleCollider2D capsule, Vector2 at, float distance, bool stood)
    {
        // Who stood stays on the ground down a step or a slope.
        var reach = MathF.Max(distance, stood ? _stepOffset + Skin : 0f) + Skin;
        if (world.Sweep(this, capsule, at, new Vector2(0f, -reach)) is not { } met)
        {
            return at + new Vector2(0f, -distance);
        }

        var gets = Before(met, Vector2.Down);
        if (Surface(world, capsule, at, met) is { } normal)
        {
            Stand(met, normal);
            return at + new Vector2(0f, -gets);
        }

        if (gets >= distance)
        {
            return at + new Vector2(0f, -distance);
        }

        // Too steep: it slides down.
        var from = at;
        at.Y -= gets;
        var down = Up(met.Normal, MathF.Sign(met.Normal.X));
        var slides = (distance - gets) * MathF.Abs(down.Y);
        if (world.Sweep(this, capsule, at, down * (slides + Skin)) is not { } next)
        {
            return at + (down * slides);
        }

        at += down * MathF.Min(Before(next, down), slides);
        if (Surface(world, capsule, at, next) is { } flat)
        {
            Stand(next, flat);
        }
        else if (Vector2.Distance(from, at) < distance * 0.2f)
        {
            Stand(next, Vector2.Up); // between two steep sides: it cannot fall any further
        }

        return at;
    }

    private Vector2 Glide(PhysicsWorld2D world, CapsuleCollider2D capsule, Vector2 at, Vector2 motion, bool pushes)
    {
        var left = motion;
        for (var i = 0; i < 4 && left.Magnitude > 1e-5f; i++)
        {
            var way = left.Normalized;
            if (world.Sweep(this, capsule, at, left + (way * Skin)) is not { } met)
            {
                return at + left;
            }

            var gets = MathF.Min(Before(met, way), left.Magnitude);
            at += way * gets;
            left -= way * gets;
            if (pushes)
            {
                Hit(met, way, motion.Magnitude);
            }
            else if (met.Normal.Y < -0.7f)
            {
                Collisions |= CharacterCollision2D.Above;
            }

            left -= met.Normal * Vector2.Dot(left, met.Normal);
            if (Vector2.Dot(left, motion) <= 0f)
            {
                break; // a corner
            }
        }

        return at;
    }

    private void Hit(PhysicsWorld2D.Met met, Vector2 way, float distance)
    {
        var normal = met.Normal;
        Collisions |= MathF.Abs(normal.X) > MathF.Abs(normal.Y) || way.Y == 0f
            ? way.X != 0f && way.Y == 0f ? (way.X > 0f ? CharacterCollision2D.Right : CharacterCollision2D.Left) : normal.X < 0f ? CharacterCollision2D.Right : CharacterCollision2D.Left
            : normal.Y < 0f ? CharacterCollision2D.Above : CharacterCollision2D.Below;
        var push = MathF.Abs(normal.X) > MathF.Abs(normal.Y) ? new Vector2(-MathF.Sign(normal.X), 0f) : new Vector2(0f, -MathF.Sign(normal.Y));
        IsPushing |= PhysicsWorld2D.Push(met.Collider, met.Point, push, MathF.Abs(distance) / MathF.Max(Time.DeltaTime, 1e-4f), _pushForce);
    }

    /// <summary>The slope of what it came down on, when it can stand there. On an edge, that of the top beside it.</summary>
    private Vector2? Surface(PhysicsWorld2D world, CapsuleCollider2D capsule, Vector2 at, PhysicsWorld2D.Met met)
    {
        if (Walkable(met.Normal))
        {
            return met.Normal;
        }

        var (a, b, radius) = capsule.Around(at);
        var feet = MathF.Min(a.Y, b.Y) - radius - met.Distance;
        if (met.Normal.Y < 0.05f || met.Point.Y - feet > _stepOffset)
        {
            return null; // more beside it than under it
        }

        foreach (var side in (ReadOnlySpan<float>)[-Edge, Edge])
        {
            if (world.Under(this, capsule, met.Point + new Vector2(side, Edge * 2f), Edge * 4f) is { } top && Walkable(top.Normal) && top.Point.Y <= met.Point.Y + Edge)
            {
                return top.Normal;
            }
        }

        return null;
    }

    private bool Walkable(Vector2 normal) => normal.Y >= MathF.Cos((_slopeLimit + 0.5f) * Mathf.Deg2Rad);

    /// <summary>Along a surface to that side.</summary>
    private static Vector2 Up(Vector2 normal, float side) => new Vector2(normal.Y, -normal.X) * side;

    /// <summary>How far it goes before what it meets, with a little room left.</summary>
    private static float Before(PhysicsWorld2D.Met met, Vector2 way) => MathF.Max(0f, met.Distance - (Skin / MathF.Max(0.2f, -Vector2.Dot(way, met.Normal))));
}
