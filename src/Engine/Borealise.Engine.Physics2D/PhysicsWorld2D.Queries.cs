// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Box2D.NET;
using Borealise.Engine.Mathematics;
using static Box2D.NET.B2Bodies;
using static Box2D.NET.B2Distances;
using static Box2D.NET.B2MathFunction;
using static Box2D.NET.B2Shapes;
using static Box2D.NET.B2Types;
using static Box2D.NET.B2Worlds;

namespace Borealise.Engine;

/// <summary>What is where, and what is in the way. Every question sees the objects as they are now, also those made a moment ago.</summary>
public sealed partial class PhysicsWorld2D
{
    private const float Farthest = 1e6f;
    private readonly HashSet<Collider2D> _foundOnce = [];
    private b2OverlapResultFcn? _collect;
    private List<Collider2D> _into = [];
    private uint _wanted;
    private bool _wantsTriggers;
    private B2ContactData[] _contacts = new B2ContactData[16];

    /// <summary>Closest collider along the ray, or null. Colliders containing the origin are ignored (ground checks start inside the caster's own collider).</summary>
    public RaycastHit2D? Raycast(Vector2 origin, Vector2 direction, float distance, uint layerMask = uint.MaxValue, bool triggers = false) =>
        Asked(Cast(null, origin, direction, distance, layerMask, triggers), origin, Vector2.Zero, 0f, false, direction, distance);

    /// <summary>Everything along the ray, the closest first; each collider once.</summary>
    public IReadOnlyList<RaycastHit2D> RaycastAll(Vector2 origin, Vector2 direction, float distance, uint layerMask = uint.MaxValue, bool triggers = false)
    {
        var hits = new List<RaycastHit2D>();
        _ = Cast(null, origin, direction, distance, layerMask, triggers, hits);
        IReadOnlyList<RaycastHit2D> sorted = [.. hits.OrderBy(h => h.Distance).DistinctBy(h => h.Collider)];
        _ = Asked(sorted.Count > 0 ? sorted[^1] : null, origin, Vector2.Zero, 0f, false, direction, distance);
        return sorted;
    }

    public RaycastHit2D? CircleCast(Vector2 origin, float radius, Vector2 direction, float distance, uint layerMask = uint.MaxValue, bool triggers = false) =>
        Asked(Cast(b2MakeProxy(Rigidbody2D.Convert(origin), 1, MathF.Max(radius, 0f)), origin, direction, distance, layerMask, triggers), origin, Vector2.One * (radius * 2f), 0f, true, direction, distance);

    /// <param name="angle">How the box is turned, in degrees.</param>
    public RaycastHit2D? BoxCast(Vector2 origin, Vector2 size, float angle, Vector2 direction, float distance, uint layerMask = uint.MaxValue, bool triggers = false) =>
        Asked(Cast(BoxProxy(origin, size, angle), origin, direction, distance, layerMask, triggers), origin, size, angle, false, direction, distance);

    /// <summary>Everything in a circle; the list is emptied first.</summary>
    public void OverlapCircle(Vector2 center, float radius, List<Collider2D> into, uint layerMask = uint.MaxValue, bool triggers = false)
    {
        Overlap(b2MakeProxy(Rigidbody2D.Convert(center), 1, MathF.Max(radius, 0f)), into, layerMask, triggers);
        if (_keepsQueries)
        {
            Remember(new PhysicsQuery2D(center, Vector2.One * (radius * 2f), 0f, true, Vector2.Zero, 0f, into.Count > 0));
        }
    }

    /// <summary>Everything in a box; the list is emptied first.</summary>
    /// <param name="angle">How the box is turned, in degrees.</param>
    public void OverlapBox(Vector2 center, Vector2 size, float angle, List<Collider2D> into, uint layerMask = uint.MaxValue, bool triggers = false)
    {
        Overlap(BoxProxy(center, size, angle), into, layerMask, triggers);
        if (_keepsQueries)
        {
            Remember(new PhysicsQuery2D(center, size, angle, false, Vector2.Zero, 0f, into.Count > 0));
        }
    }

    internal static void ContactsOf(Collider2D collider, List<Collider2D> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        if (collider.GameObject.Scene.Systems.Get<PhysicsWorld2D>() is { } world)
        {
            world.Flush();
            if (collider.BodyObject is { } body && world._bindings.TryGetValue(body, out var binding))
            {
                _ = world.Touched(binding, other =>
                {
                    if (!into.Contains(other))
                    {
                        into.Add(other);
                    }

                    return false;
                }, collider);
            }
        }
    }

    internal static bool Touches(Rigidbody2D body, uint layerMask)
    {
        if (body.GameObject.Scene.Systems.Get<PhysicsWorld2D>() is not { } world)
        {
            return false;
        }

        world.Flush();
        return world._bindings.TryGetValue(body.GameObject, out var binding) && world.Touched(binding, other => (layerMask & (1u << other.Layer)) != 0);
    }

    /// <summary>Asks about everything a body touches until the answer is yes.</summary>
    private bool Touched(Binding binding, Predicate<Collider2D> is_, Collider2D? only = null)
    {
        if (!b2Body_IsValid(binding.Body))
        {
            return false;
        }

        var most = b2Body_GetContactCapacity(binding.Body);
        if (most > _contacts.Length)
        {
            _contacts = new B2ContactData[most * 2];
        }

        var count = b2Body_GetContactData(binding.Body, _contacts, most);
        for (var i = 0; i < count; i++)
        {
            if (Resolve(_contacts[i].shapeIdA, _contacts[i].shapeIdB) is not var (a, b))
            {
                continue;
            }

            var (own, other) = binding.Colliders.Contains(a) ? (a, b) : (b, a);
            if ((only is null || own == only) && is_(other))
            {
                return true;
            }
        }

        return false;
    }

    private static B2ShapeProxy BoxProxy(Vector2 center, Vector2 size, float angle)
    {
        var half = Vector2.Abs(size) * 0.5f;
        var turn = b2MakeRot(angle * Mathf.Deg2Rad);
        return b2MakeOffsetProxy([new(-half.X, -half.Y), new(half.X, -half.Y), new(half.X, half.Y), new(-half.X, half.Y)], 4, 0f, Rigidbody2D.Convert(center), in turn);
    }

    /// <param name="shape">Moved along; null: a ray.</param>
    /// <param name="all">Takes every hit, in no order.</param>
    private RaycastHit2D? Cast(B2ShapeProxy? shape, Vector2 origin, Vector2 direction, float distance, uint layerMask, bool triggers, List<RaycastHit2D>? all = null)
    {
        Flush();
        if (!_hasWorld || direction == Vector2.Zero || !(distance > 0f))
        {
            return null;
        }

        FollowLayers();
        var way = direction.Normalized;
        var translation = way * Math.Min(distance, Farthest);
        var filter = Asked(layerMask);
        RaycastHit2D? closest = null;
        float Hit(B2ShapeId id, B2Vec2 point, B2Vec2 normal, float fraction, object context)
        {
            // Box2D reports a shape containing the origin as a hit at fraction 0 with a zero normal; a shape that starts in one has a normal.
            var startsInside = fraction == 0f && (shape is not null || (normal.X == 0f && normal.Y == 0f));
            if (startsInside || !_shapes.TryGetValue(Key(id), out var collider) || (collider.IsTrigger && !triggers) || (collider is { OneWay: true, IsTrigger: false } && Vector2.Dot(way, Up(collider)) > 0.01f))
            {
                return -1f; // ignore and continue
            }

            var hit = new RaycastHit2D(collider, Rigidbody2D.Convert(point), Rigidbody2D.Convert(normal), fraction * translation.Magnitude);
            if (all is not null)
            {
                all.Add(hit);
                return 1f;
            }

            closest = hit;
            return fraction; // clip the ray: only closer hits are reported from now on
        }

        if (shape is { } moved)
        {
            _ = b2World_CastShape(_world, ref moved, Rigidbody2D.Convert(translation), in filter, Hit, null);
        }
        else
        {
            _ = b2World_CastRay(_world, Rigidbody2D.Convert(origin), Rigidbody2D.Convert(translation), in filter, Hit, null);
        }

        return closest;
    }

    private void Overlap(B2ShapeProxy shape, List<Collider2D> into, uint layerMask, bool triggers)
    {
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        Flush();
        if (!_hasWorld)
        {
            return;
        }

        FollowLayers();
        _foundOnce.Clear();
        (_into, _wanted, _wantsTriggers) = (into, layerMask, triggers);
        var filter = Asked(layerMask);
        _ = b2World_OverlapShape(_world, ref shape, in filter, _collect ??= Collect, null);
        _into = [];
    }

    private bool Collect(B2ShapeId shape, object context)
    {
        if (_shapes.TryGetValue(Key(shape), out var collider) && (_wantsTriggers || !collider.IsTrigger) && (_wanted & (1u << collider.Layer)) != 0 && _foundOnce.Add(collider))
        {
            _into.Add(collider);
        }

        return true;
    }

    private static B2QueryFilter Asked(uint layerMask) => new() { categoryBits = ulong.MaxValue, maskBits = layerMask };
}
