// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Box2D.NET;
using Borealise.Engine.Mathematics;
using static Box2D.NET.B2Bodies;
using static Box2D.NET.B2Shapes;

namespace Borealise.Engine;

/// <summary>Collision layers and platforms that hold from one side.</summary>
public sealed partial class PhysicsWorld2D
{
    private const float NearTop = 0.05f;
    private readonly Dictionary<(ShapeKey Platform, ShapeKey Other), (bool Holds, int Step)> _platforms = [];
    private b2PreSolveFcn? _holds;
    private int _layersSeen;
    private int _step;
    private float _stepSeconds;

    internal static void Teleported(Rigidbody2D body)
    {
        if (body.GameObject.Scene.Systems.Get<PhysicsWorld2D>() is { } world && world._bindings.TryGetValue(body.GameObject, out var binding))
        {
            binding.Teleports = true;
        }
    }

    internal static void Driving(Rigidbody2D body)
    {
        if (body.GameObject.Scene.Systems.Get<PhysicsWorld2D>() is { } world && world._bindings.TryGetValue(body.GameObject, out var binding))
        {
            binding.Drives = true;
        }
    }

    /// <summary>Changes a collider's shapes as they are; false when it has none yet, or is about to be built again.</summary>
    internal static bool Change(Collider2D collider, Action<B2ShapeId> change)
    {
        if (collider.BodyObject is not { IsDestroyed: false } owner || owner.Scene.Systems.Get<PhysicsWorld2D>() is not { } world || world._dirty.Contains(owner) || world._dirty.Contains(collider.GameObject) || !world._bindings.TryGetValue(owner, out var binding) || !binding.Colliders.Contains(collider))
        {
            return false;
        }

        foreach (var shape in binding.Shapes)
        {
            if (world._shapes.GetValueOrDefault(Key(shape)) == collider)
            {
                change(shape);
            }
        }

        b2Body_SetAwake(binding.Body, true);
        return true;
    }

    /// <summary>Which layers collide was changed: every shape gets its new filter, and only what collides no more lets go.</summary>
    private void FollowLayers()
    {
        if (_layersSeen == _scene.PhysicsLayers.Version)
        {
            return;
        }

        _layersSeen = _scene.PhysicsLayers.Version;
        foreach (var binding in _bindings.Values)
        {
            foreach (var shape in binding.Shapes)
            {
                if (_shapes.TryGetValue(Key(shape), out var collider))
                {
                    collider.Filter(shape);
                }
            }

            b2Body_SetAwake(binding.Body, true);
        }
    }

    private void BeginPlatforms(float seconds)
    {
        (_step, _stepSeconds) = (_step + 1, seconds);
        if (_platforms.Count > 0 && _step % 64 == 0)
        {
            foreach (var old in _platforms.Where(p => p.Value.Step < _step - 1).Select(p => p.Key).ToList())
            {
                _platforms.Remove(old);
            }
        }

        foreach (var binding in _bindings.Values)
        {
            if (binding.Rigidbody is { DropsFor: > 0f } body)
            {
                body.DropsFor -= seconds;
            }
        }
    }

    /// <summary>
    /// Asked by Box2D in the middle of a step for everything that meets a platform: whether it holds. Nothing of the game may run here. It is
    /// decided when they meet and stays so until they part, so that nobody is thrown up who is half through.
    /// </summary>
    private bool Holds(B2ShapeId a, B2ShapeId b, B2Vec2 point, B2Vec2 normal, object context)
    {
        if (Resolve(a, b) is not var (first, second) || !(first.OneWay || second.OneWay))
        {
            return true;
        }

        var (platform, other, away) = first.OneWay ? (a, b, Rigidbody2D.Convert(normal)) : (b, a, -Rigidbody2D.Convert(normal));
        var (collider, visitor) = first.OneWay ? (first, second) : (second, first);
        var key = (Key(platform), Key(other));
        var up = Up(collider);
        var known = _platforms.TryGetValue(key, out var last) && last.Step >= _step - 1;
        var holds = visitor.AttachedRigidbody is not { DropsFor: > 0f } && ((known && last.Holds) || FromAbove(platform, other, point, away, up));
        _platforms[key] = (holds, _step);
        return holds;
    }

    private bool FromAbove(B2ShapeId platform, B2ShapeId other, B2Vec2 point, Vector2 away, Vector2 up)
    {
        if (Vector2.Dot(away, up) < 0.7f)
        {
            return false;
        }

        var velocity = Rigidbody2D.Convert(b2Body_GetWorldPointVelocity(b2Shape_GetBody(other), point)) - Rigidbody2D.Convert(b2Body_GetWorldPointVelocity(b2Shape_GetBody(platform), point));
        var falls = -Vector2.Dot(velocity, up);
        if (falls < -0.01f)
        {
            return false;
        }

        // Its feet are about at the top; how far they got below it in this step counts. For a platform that is slanted the normal has to do.
        var (top, feet) = (b2Shape_GetAABB(platform), b2Shape_GetAABB(other));
        var depth = up.Y > 0.99f ? top.upperBound.Y - feet.lowerBound.Y
            : up.Y < -0.99f ? feet.upperBound.Y - top.lowerBound.Y
            : up.X > 0.99f ? top.upperBound.X - feet.lowerBound.X
            : up.X < -0.99f ? feet.upperBound.X - top.lowerBound.X
            : 0f;
        return depth <= NearTop + (falls * _stepSeconds);
    }

    /// <summary>The side of a platform that holds.</summary>
    private static Vector2 Up(Collider2D collider)
    {
        var (sin, cos) = MathF.SinCos(collider.Transform.Rotation2D * Mathf.Deg2Rad);
        return new Vector2(-sin, cos) * (collider.Transform.LossyScale.Y < 0f ? -1f : 1f);
    }
}
