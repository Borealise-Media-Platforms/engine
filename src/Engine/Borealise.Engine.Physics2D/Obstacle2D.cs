// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine;

/// <summary>A box or a circle that is in somebody's way, as it stands now: a door, a crate, a pillar. For <see cref="Agent2D"/>.</summary>
/// <param name="Loose">It can be pushed: in the way, but nobody hides behind it.</param>
internal readonly record struct Obstacle2D(GameObject Owner, Vector2 Center, Vector2 Half, float Round, Vector2 Side, bool Loose)
{
    /// <summary>From its middle to its farthest point.</summary>
    public float Reach => Half.Magnitude + Round;

    public static Obstacle2D? Of(Collider2D collider, bool loose)
    {
        var transform = collider.Transform;
        var scale = Vector2.Abs((Vector2)transform.LossyScale);
        var center = (Vector2)transform.TransformPoint(new Vector3(collider.Offset.X, collider.Offset.Y, 0f));
        var (sin, cos) = MathF.SinCos(transform.Rotation2D * Mathf.Deg2Rad);
        return collider switch
        {
            BoxCollider2D box => new Obstacle2D(collider.GameObject, center, Vector2.Scale(box.Size, scale) * 0.5f, 0f, new Vector2(cos, sin), loose),
            CapsuleCollider2D capsule => new Obstacle2D(collider.GameObject, center, Vector2.Scale(capsule.Size, scale) * 0.5f, 0f, new Vector2(cos, sin), loose),
            CircleCollider2D circle => new Obstacle2D(collider.GameObject, center, Vector2.Zero, circle.Radius * MathF.Max(scale.X, scale.Y), new Vector2(cos, sin), loose),
            _ => null,
        };
    }

    /// <summary>How far a point is from it; 0 inside.</summary>
    /// <param name="atLeast">Taken for at least so thick, half of it: a thin door between two cells is in the way of both.</param>
    public float Distance(Vector2 point, float atLeast = 0f)
    {
        var off = point - Center;
        if (Round > 0f)
        {
            return MathF.Max(0f, off.Magnitude - MathF.Max(Round, atLeast));
        }

        var x = MathF.Abs((off.X * Side.X) + (off.Y * Side.Y)) - MathF.Max(Half.X, atLeast);
        var y = MathF.Abs((off.Y * Side.X) - (off.X * Side.Y)) - MathF.Max(Half.Y, atLeast);
        return new Vector2(MathF.Max(0f, x), MathF.Max(0f, y)).Magnitude;
    }

    /// <summary>Whether a circle of that radius gets past it on the straight way between two points.</summary>
    public bool IsClear(Vector2 from, Vector2 to, float radius)
    {
        var way = to - from;
        var along = way == Vector2.Zero ? 0f : Math.Clamp((((Center.X - from.X) * way.X) + ((Center.Y - from.Y) * way.Y)) / ((way.X * way.X) + (way.Y * way.Y)), 0f, 1f);
        if (Vector2.Distance(from + (way * along), Center) >= Reach + radius)
        {
            return true;
        }

        var steps = Math.Max(1, (int)MathF.Ceiling(way.Magnitude / 0.1f));
        for (var i = 0; i <= steps; i++)
        {
            if (Distance(from + (way * ((float)i / steps)), 0.06f) < radius)
            {
                return false;
            }
        }

        return true;
    }
}
