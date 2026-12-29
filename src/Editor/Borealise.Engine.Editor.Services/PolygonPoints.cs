// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>The corners of a <see cref="PolygonCollider2D"/> in the Scene view: which one the mouse is at, moved, new ones and ones taken away.</summary>
public static class PolygonPoints
{
    private const float CornerPixels = 9f;
    private const float EdgePixels = 6f;

    /// <summary>The corners in the world.</summary>
    public static Vector2[] InWorld(PolygonCollider2D polygon)
    {
        ArgumentNullException.ThrowIfNull(polygon);
        return [.. polygon.Points.Select(p => (Vector2)polygon.Transform.TransformPoint(p + polygon.Offset))];
    }

    /// <summary>The corner at a place, or else the edge there by its first corner; null when it is neither.</summary>
    /// <param name="upp">World units to a pixel.</param>
    public static (int Index, bool IsEdge)? Hit(PolygonCollider2D polygon, Vector2 mouse, float upp)
    {
        var points = InWorld(polygon);
        var corner = Enumerable.Range(0, points.Length).Where(i => Vector2.Distance(points[i], mouse) <= CornerPixels * upp).OrderBy(i => Vector2.Distance(points[i], mouse)).Take(1).ToList();
        if (corner is [var near])
        {
            return (near, false);
        }

        var edge = Enumerable.Range(0, points.Length).Where(i => PictureOutline.Distance(mouse, points[i], points[(i + 1) % points.Length]) <= EdgePixels * upp).Take(1).ToList();
        return edge is [var first] ? (first, true) : null;
    }

    public static void Move(PolygonCollider2D polygon, int index, Vector2 world)
    {
        ArgumentNullException.ThrowIfNull(polygon);
        if (Local(polygon, world) is { } place && index >= 0 && index < polygon.Points.Length)
        {
            var points = polygon.Points.ToArray();
            points[index] = place;
            polygon.Points = points; // a new list: undo and other objects never share one
        }
    }

    /// <summary>A new corner on the edge after <paramref name="edge"/>; gives its number.</summary>
    public static int Add(PolygonCollider2D polygon, int edge, Vector2 world)
    {
        ArgumentNullException.ThrowIfNull(polygon);
        if (Local(polygon, world) is { } place)
        {
            polygon.Points = [.. polygon.Points[..(edge + 1)], place, .. polygon.Points[(edge + 1)..]];
        }

        return edge + 1;
    }

    /// <summary>Takes a corner away; the last three stay.</summary>
    public static bool Remove(PolygonCollider2D polygon, int index)
    {
        ArgumentNullException.ThrowIfNull(polygon);
        if (polygon.Points.Length <= 3 || index < 0 || index >= polygon.Points.Length)
        {
            return false;
        }

        polygon.Points = [.. polygon.Points.Where((_, i) => i != index)];
        return true;
    }

    /// <summary>Around what can be seen of the sprite on the same object.</summary>
    /// <param name="outline">Places from 0 to 1 in its picture (<see cref="PictureOutline"/>).</param>
    public static void Take(PolygonCollider2D polygon, SpriteRenderer sprite, IReadOnlyList<Vector2> outline)
    {
        ArgumentNullException.ThrowIfNull(polygon);
        ArgumentNullException.ThrowIfNull(sprite);
        ArgumentNullException.ThrowIfNull(outline);
        polygon.Offset = Vector2.Zero;
        polygon.Points = [.. outline.Select(p => Vector2.Scale(new Vector2(sprite.FlipX ? 1f - p.X : p.X, sprite.FlipY ? 1f - p.Y : p.Y) - sprite.Pivot, sprite.Size))];
    }

    private static Vector2? Local(PolygonCollider2D polygon, Vector2 world) =>
        polygon.Transform.LossyScale is { X: not 0f, Y: not 0f, Z: not 0f } ? (Vector2)polygon.Transform.InverseTransformPoint(new Vector3(world.X, world.Y, polygon.Transform.Position.Z)) - polygon.Offset : null;
}
