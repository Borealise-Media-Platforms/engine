// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// The shapes of 2D colliders as boxes that can be dragged in the Scene view. They lie where the physics has them, also
/// on a mirrored object; a circle takes the larger side of the scale.
/// </summary>
public static class ColliderShapes
{
    /// <summary>The colliders of an object whose shape is their own (a tilemap's comes from its tiles).</summary>
    public static IEnumerable<Collider2D> Of(GameObject gameObject)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        return gameObject.GetComponents<Collider2D>().Where(c => c is BoxCollider2D or CapsuleCollider2D or CircleCollider2D);
    }

    /// <summary>The object has a collider whose shape can be edited in the Scene view.</summary>
    public static bool Has(GameObject gameObject)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        return Of(gameObject).Any() || gameObject.GetComponent<PolygonCollider2D>() is not null;
    }

    /// <summary>The middle of the side a <see cref="Collider2D.OneWay"/> platform holds from, and the way out of it.</summary>
    public static (Vector2 At, Vector2 Up)? Side(Collider2D collider)
    {
        ArgumentNullException.ThrowIfNull(collider);
        Vector2[] corners = collider is PolygonCollider2D polygon ? PolygonPoints.InWorld(polygon)
            : collider is not TilemapCollider2D && BoxOf(collider) is { } shape ? SceneEditing.Corners(shape.Box, shape.Space)
            : SceneEditing.TreeRect(collider.GameObject) is { } tree ? SceneEditing.Corners(tree, collider.Transform.LocalToWorldMatrix) : [];
        if (corners.Length == 0)
        {
            return null;
        }

        var up = Vector2.Rotate(collider.Transform.LossyScale.Y < 0f ? Vector2.Down : Vector2.Up, collider.Transform.Rotation2D);
        var along = new Vector2(up.Y, -up.X);
        var middle = (corners.Min(c => Vector2.Dot(c, along)) + corners.Max(c => Vector2.Dot(c, along))) * 0.5f;
        return ((along * middle) + (up * corners.Max(c => Vector2.Dot(c, up))), up);
    }

    /// <summary>A collider's box, and the space it lies in; null when its object is scaled to nothing.</summary>
    public static (Rect Box, Matrix4x4 Space)? BoxOf(Collider2D collider)
    {
        ArgumentNullException.ThrowIfNull(collider);
        var scale = Scale(collider);
        return scale.X == 0f || scale.Y == 0f ? null
            : (Local(collider), Matrix4x4.TRS(collider.Transform.Position, Quaternion.Euler(0f, 0f, collider.Transform.Rotation2D), new Vector3(scale.X, scale.Y, 1f)));
    }

    /// <summary>Gives the collider the shape of the box, in the units <see cref="BoxOf"/> gave it.</summary>
    public static void Set(Collider2D collider, Rect box)
    {
        ArgumentNullException.ThrowIfNull(collider);
        switch (collider)
        {
            case BoxCollider2D shape:
                (shape.Size, shape.Offset) = (box.Size, box.Center);
                break;
            case CapsuleCollider2D capsule:
                (capsule.Size, capsule.Offset) = (box.Size, box.Center);
                break;
            case CircleCollider2D circle:
                var real = Vector2.Abs((Vector2)circle.Transform.LossyScale);
                var larger = MathF.Max(real.X, real.Y);
                circle.Radius = box.Width * 0.5f;
                circle.Offset = new Vector2(real.X > 0f ? box.Center.X * larger / real.X : 0f, real.Y > 0f ? box.Center.Y * larger / real.Y : 0f);
                break;
        }
    }

    internal static Rect Local(Collider2D collider)
    {
        switch (collider)
        {
            case BoxCollider2D box:
                return new Rect(box.Offset - (box.Size * 0.5f), box.Size);
            case CapsuleCollider2D capsule:
                return new Rect(capsule.Offset - (capsule.Size * 0.5f), capsule.Size);
            case CircleCollider2D circle:
                var side = Vector2.One * circle.Radius;
                var real = Vector2.Abs((Vector2)circle.Transform.LossyScale);
                var larger = MathF.Max(real.X, real.Y);
                var middle = larger > 0f ? new Vector2(circle.Offset.X * real.X / larger, circle.Offset.Y * real.Y / larger) : circle.Offset;
                return new Rect(middle - side, side * 2f);
            default:
                return default;
        }
    }

    private static Vector2 Scale(Collider2D collider)
    {
        var scale = (Vector2)collider.Transform.LossyScale;
        var larger = MathF.Max(MathF.Abs(scale.X), MathF.Abs(scale.Y));
        return collider is CircleCollider2D ? new Vector2(MathF.CopySign(larger, scale.X), MathF.CopySign(larger, scale.Y)) : scale;
    }
}
