// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Box2D.NET;
using Borealise.Engine.Mathematics;
using static Box2D.NET.B2Bodies;
using static Box2D.NET.B2Distances;
using static Box2D.NET.B2Movers;
using static Box2D.NET.B2Shapes;
using static Box2D.NET.B2Worlds;

namespace Borealise.Engine;

/// <summary>What a <see cref="CharacterController2D"/> asks: what its capsule meets on its way, what it is stuck in, and how fast its ground goes.</summary>
public sealed partial class PhysicsWorld2D
{
    private const int MostPlanes = 16;
    private readonly B2CollisionPlane[] _planes = new B2CollisionPlane[MostPlanes];

    /// <summary>What a capsule meets first.</summary>
    /// <param name="Distance">How far it gets.</param>
    internal readonly record struct Met(Collider2D Collider, Vector2 Point, Vector2 Normal, float Distance);

    /// <summary>How many steps there have been.</summary>
    internal int StepNumber => _step;

    /// <summary>Moves the capsule of <paramref name="who"/>, as if it stood at <paramref name="at"/>, until it meets something.</summary>
    internal Met? Sweep(CharacterController2D who, CapsuleCollider2D capsule, Vector2 at, Vector2 way, Collider2D? but = null)
    {
        Flush();
        var length = way.Magnitude;
        if (!_hasWorld || length < 1e-6f)
        {
            return null;
        }

        var (a, b, radius) = capsule.Around(at);
        var proxy = b2MakeProxy([Rigidbody2D.Convert(a), Rigidbody2D.Convert(b)], 2, radius);
        Met? closest = null;
        var filter = FilterOf(capsule);
        _ = b2World_CastShape(_world, ref proxy, Rigidbody2D.Convert(way), in filter, (id, point, normal, fraction, _) =>
        {
            var out_ = Rigidbody2D.Convert(normal);
            if (out_ == Vector2.Zero || Vector2.Dot(out_, way) >= 0f || Solid(who, id) is not { } collider || collider == but || !HoldsFor(who, collider, way / length, out_))
            {
                return -1f; // it starts inside, leaves it, or passes
            }

            closest = new Met(collider, Rigidbody2D.Convert(point), out_, fraction * length);
            return fraction;
        }, null);
        return closest;
    }

    /// <summary>The surface under a point, for one who stands on the edge of something.</summary>
    internal Met? Under(CharacterController2D who, CapsuleCollider2D capsule, Vector2 from, float length)
    {
        Met? closest = null;
        var filter = FilterOf(capsule);
        _ = b2World_CastRay(_world, Rigidbody2D.Convert(from), new B2Vec2(0f, -length), in filter, (id, point, normal, fraction, _) =>
        {
            var out_ = Rigidbody2D.Convert(normal);
            if (out_ == Vector2.Zero || Solid(who, id) is not { } collider || !HoldsFor(who, collider, Vector2.Down, out_))
            {
                return -1f;
            }

            closest = new Met(collider, Rigidbody2D.Convert(point), out_, fraction * length);
            return fraction;
        }, null);
        return closest;
    }

    /// <summary>The way out of what has moved into it. Loose bodies get out of the way themselves.</summary>
    /// <param name="room">How far from it.</param>
    /// <param name="deep">How deep it is in something; 0: in nothing.</param>
    internal Vector2 WayOut(CharacterController2D who, CapsuleCollider2D capsule, Vector2 at, float room, out float deep)
    {
        deep = 0f;
        Flush();
        if (!_hasWorld)
        {
            return Vector2.Zero;
        }

        var (a, b, radius) = capsule.Around(at);
        var mover = new B2Capsule { center1 = Rigidbody2D.Convert(a), center2 = Rigidbody2D.Convert(b), radius = radius };
        var filter = FilterOf(capsule);
        var count = 0;
        bool Take(B2ShapeId id, ref B2PlaneResult found, object context)
        {
            if (count < MostPlanes && found.hit && found.plane.offset > 0f && Solid(who, id) is { } collider && (!collider.OneWay || collider == who.Ground)
                && b2Body_GetType(b2Shape_GetBody(id)) != B2BodyType.b2_dynamicBody)
            {
                var plane = found.plane;
                plane.offset += room; // all the way out: a cast that starts in something passes through it
                _planes[count++] = new B2CollisionPlane { plane = plane, pushLimit = float.MaxValue };
            }

            return true;
        }

        b2World_CollideMover(_world, in mover, in filter, Take, null);
        if (count == 0)
        {
            return Vector2.Zero;
        }

        for (var i = 0; i < count; i++)
        {
            deep = MathF.Max(deep, _planes[i].plane.offset - room);
        }

        return Rigidbody2D.Convert(b2SolvePlanes(default, _planes, count).translation);
    }

    /// <summary>How fast a point of what somebody stands on goes, also when it is moved by its transform.</summary>
    internal Vector2 SpeedOf(Collider2D ground, Vector2 at, float step)
    {
        if (ground.IsDestroyed || ground.BodyObject is not { IsDestroyed: false } owner || !_bindings.TryGetValue(owner, out var binding) || !b2Body_IsValid(binding.Body) || b2Body_GetType(binding.Body) == B2BodyType.b2_staticBody)
        {
            return Vector2.Zero;
        }

        var place = Place(binding);
        var (from, to) = place != (binding.Position, binding.Rotation) ? ((binding.Position, binding.Rotation), place) : (binding.Previous, (binding.Position, binding.Rotation));
        var own = Rigidbody2D.Convert(b2Body_GetWorldPointVelocity(binding.Body, Rigidbody2D.Convert(at)));
        if (own != Vector2.Zero || !binding.Driven || from == to || step <= 0f || Vector2.Distance(from.Item1, to.Item1) > FarthestDrive)
        {
            return own;
        }

        var turned = Vector2.Rotate(at - from.Item1, Mathf.DeltaAngle(from.Item2, to.Item2));
        return (to.Item1 + turned - at) / step;
    }

    /// <summary>Pushes a loose body until it goes as fast as who pushes it. False when it is none.</summary>
    internal static bool Push(Collider2D collider, Vector2 at, Vector2 way, float speed, float force)
    {
        if (collider.AttachedRigidbody is not { BodyType: RigidbodyType2D.Dynamic, HasBody: true } body)
        {
            return false;
        }

        if (force > 0f && Vector2.Dot(body.Velocity, way) < speed)
        {
            // At the height of its middle, so that a crate slides instead of tipping over.
            b2Body_ApplyForceToCenter(body.Body, Rigidbody2D.Convert(way * force), true);
        }

        return force > 0f;
    }

    /// <summary>The box around a collider as it is in the world, or null while it has no shapes.</summary>
    internal Rect? AreaOf(Collider2D collider)
    {
        Flush();
        if (collider.BodyObject is not { } owner || !_bindings.TryGetValue(owner, out var binding))
        {
            return null;
        }

        Rect? area = null;
        foreach (var shape in binding.Shapes)
        {
            if (_shapes.GetValueOrDefault(Key(shape)) == collider)
            {
                var box = b2Shape_GetAABB(shape);
                var (min, max) = (Rigidbody2D.Convert(box.lowerBound), Rigidbody2D.Convert(box.upperBound));
                area = area is { } so ? Rect.FromMinMax(Vector2.Min(so.Min, min), Vector2.Max(so.Max, max)) : Rect.FromMinMax(min, max);
            }
        }

        return area;
    }

    private B2QueryFilter FilterOf(Collider2D collider)
    {
        FollowLayers();
        return new B2QueryFilter { categoryBits = 1ul << collider.Layer, maskBits = _scene.PhysicsLayers.MaskOf(collider.Layer) };
    }

    private Collider2D? Solid(CharacterController2D who, B2ShapeId id) =>
        _shapes.TryGetValue(Key(id), out var collider) && !collider.IsTrigger && collider.BodyObject != who.GameObject ? collider : null;

    /// <summary>A platform holds who comes from its top, and not who wants to get down.</summary>
    private static bool HoldsFor(CharacterController2D who, Collider2D collider, Vector2 way, Vector2 out_) =>
        !collider.OneWay || (!who.PassesPlatforms && Up(collider) is var up && Vector2.Dot(way, up) < -0.01f && Vector2.Dot(out_, up) > 0.7f);
}
