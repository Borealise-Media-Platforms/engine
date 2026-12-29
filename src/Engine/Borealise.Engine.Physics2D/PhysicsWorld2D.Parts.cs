// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using static Box2D.NET.B2Bodies;
using static Box2D.NET.B2Shapes;

namespace Borealise.Engine;

/// <summary>Colliders of children in the body of the object around them.</summary>
public sealed partial class PhysicsWorld2D
{
    /// <summary>The object whose body the colliders of <paramref name="gameObject"/> belong to: itself, or one around it.</summary>
    internal static GameObject BodyOf(GameObject gameObject)
    {
        if (gameObject.IsDestroyed || IsOwn(gameObject))
        {
            return gameObject;
        }

        for (var around = gameObject.Transform.Parent; around is not null; around = around.Parent)
        {
            if (around.GameObject.GetComponent<Rigidbody2D>() is { IsActiveAndEnabled: true, IsDestroyed: false } body)
            {
                return body.ChildColliders ? around.GameObject : gameObject;
            }
        }

        return gameObject;
    }

    /// <summary>Moves by itself: a body, or a door, which turns and pushes though it hangs on something.</summary>
    private static bool IsOwn(GameObject gameObject) =>
        gameObject.GetComponent<Rigidbody2D>() is { IsActiveAndEnabled: true, IsDestroyed: false } || gameObject.GetComponent<Door2D>() is { IsActiveAndEnabled: true };

    private static List<Collider2D> CollidersOf(GameObject owner)
    {
        var found = new List<Collider2D>();
        Collect(owner);
        return found;

        void Collect(GameObject of)
        {
            found.AddRange(of.GetComponents<Collider2D>().Where(Lives));
            if (of == owner && of.GetComponent<Rigidbody2D>() is not { IsActiveAndEnabled: true, IsDestroyed: false, ChildColliders: true })
            {
                return;
            }

            foreach (var child in of.Transform.Children)
            {
                if (child.GameObject.ActiveInHierarchy && !IsOwn(child.GameObject))
                {
                    Collect(child.GameObject);
                }
            }
        }
    }

    private static Placement2D PlaceIn(GameObject owner, Collider2D collider)
    {
        var own = collider.Transform;
        if (collider.GameObject == owner)
        {
            return new Placement2D(Vector2.Zero, 0f, (Vector2)own.LossyScale);
        }

        var body = owner.Transform;
        var off = Vector2.Rotate((Vector2)own.Position - (Vector2)body.Position, -body.Rotation2D);
        return new Placement2D(off, Mathf.DeltaAngle(body.Rotation2D, own.Rotation2D) * Mathf.Deg2Rad, (Vector2)own.LossyScale);
    }

    private void Build(Binding binding, Collider2D collider, Placement2D place)
    {
        collider.BodyObject = binding.Owner;
        if (collider.GameObject != binding.Owner)
        {
            binding.Parts[collider] = place;
        }

        foreach (var shape in collider.CreateShapes(binding.Body, collider.CreateDefinition(), place))
        {
            binding.Shapes.Add(shape);
            _shapes[Key(shape)] = collider;
        }
    }

    /// <summary>A child that moved on its body takes its shapes along; the body keeps its speed and its forces.</summary>
    private void FollowParts(Binding binding)
    {
        if (binding.Parts.Count == 0 || _dirty.Contains(binding.Owner))
        {
            return;
        }

        foreach (var (part, before) in binding.Parts.ToList())
        {
            if (!Lives(part) || BodyOf(part.GameObject) != binding.Owner)
            {
                _dirty.Add(binding.Owner);
                return;
            }

            var now = PlaceIn(binding.Owner, part);
            if (now.IsNear(before))
            {
                continue;
            }

            if (part is TilemapCollider2D)
            {
                _dirty.Add(binding.Owner); // its outline is a chain, which goes only as a whole
                return;
            }

            foreach (var shape in binding.Shapes.Where(s => _shapes.GetValueOrDefault(Key(s)) == part).ToList())
            {
                _shapes.Remove(Key(shape));
                binding.Shapes.Remove(shape);
                b2DestroyShape(shape, false);
            }

            Leave([part], [part]);
            Build(binding, part, now);
            b2Body_ApplyMassFromShapes(binding.Body);
            b2Body_SetAwake(binding.Body, true);
        }
    }
}
