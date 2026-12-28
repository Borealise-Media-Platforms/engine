// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>A handle of a box: -1, 0 or 1 across and up; (0, 0) is the box itself, taken to move it.</summary>
public readonly record struct BoxHandle(int X, int Y)
{
    public static BoxHandle Body { get; } = new(0, 0);

    public bool IsCorner => X != 0 && Y != 0;
}

/// <summary>
/// The arithmetic of resizing a box by its corners and edges. It knows only a rectangle and the space it lies in (which may turn,
/// stretch and mirror it), so sprites, groups, colliders and flat layouts share it.
/// </summary>
public static class RectTool
{
    public const float HitPixels = 8f;

    /// <summary>The smallest a side gets: a box never turns inside out under the mouse.</summary>
    public const float Smallest = 0.01f;

    /// <summary>The corners first: they win over the edges they end.</summary>
    public static IReadOnlyList<BoxHandle> Handles { get; } = [new(-1, -1), new(1, -1), new(1, 1), new(-1, 1), new(0, -1), new(1, 0), new(0, 1), new(-1, 0)];

    /// <summary>Where a handle is on the box.</summary>
    public static Vector2 At(Rect box, BoxHandle handle) =>
        box.Center + new Vector2((box.Max.X - box.Min.X) * 0.5f * handle.X, (box.Max.Y - box.Min.Y) * 0.5f * handle.Y);

    /// <summary>The handle under the mouse: a corner, an edge anywhere along it, or the box's inside; null beside it.</summary>
    /// <param name="space">From the box's own units to the world.</param>
    public static BoxHandle? Hit(Rect box, Matrix4x4 space, Vector2 world, float unitsPerPixel)
    {
        Vector2 World(Vector2 local) => (Vector2)space.MultiplyPoint3x4(local);
        var near = HitPixels * unitsPerPixel;
        foreach (var corner in Handles.Where(h => h.IsCorner))
        {
            if (Vector2.Distance(World(At(box, corner)), world) <= near)
            {
                return corner;
            }
        }

        foreach (var edge in Handles.Where(h => !h.IsCorner))
        {
            var (from, to) = edge.X == 0 ? (new BoxHandle(-1, edge.Y), new BoxHandle(1, edge.Y)) : (new BoxHandle(edge.X, -1), new BoxHandle(edge.X, 1));
            var (a, b) = (World(At(box, from)), World(At(box, to)));
            var along = b - a;
            var t = along.SqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(world - a, along) / along.SqrMagnitude) : 0f;
            if (Vector2.Distance(world, a + (along * t)) <= near)
            {
                return edge;
            }
        }

        var corners = SceneEditing.Corners(box, space);
        var (left, right) = (false, false);
        for (var i = 0; i < 4; i++)
        {
            var (a, b) = (corners[i], corners[(i + 1) % 4]);
            var side = ((b.X - a.X) * (world.Y - a.Y)) - ((b.Y - a.Y) * (world.X - a.X));
            (left, right) = (left || side > 0f, right || side < 0f);
        }

        return left && right ? null : BoxHandle.Body;
    }

    /// <summary>The box with a handle dragged to <paramref name="to"/> (in the box's units); the other side stays, or the middle with <paramref name="fromCenter"/>.</summary>
    /// <param name="proportional">Both sides grow by the same factor, the larger of the two asked for.</param>
    public static Rect Resize(Rect box, BoxHandle handle, Vector2 to, bool proportional = false, bool fromCenter = false)
    {
        if (handle == BoxHandle.Body)
        {
            return box;
        }

        var (size, middle) = (box.Max - box.Min, box.Center);
        float Side(int way, float at, float center, float side) =>
            way == 0 ? side : MathF.Max(Smallest, fromCenter ? 2f * (at - center) * way : ((at - center) * way) + (side * 0.5f));
        var now = new Vector2(Side(handle.X, to.X, middle.X, size.X), Side(handle.Y, to.Y, middle.Y, size.Y));
        if (proportional && size is { X: > 0f, Y: > 0f })
        {
            var factor = handle.X == 0 ? now.Y / size.Y : handle.Y == 0 ? now.X / size.X : MathF.Max(now.X / size.X, now.Y / size.Y);
            now = size * MathF.Max(factor, MathF.Max(Smallest / size.X, Smallest / size.Y));
        }

        var anchor = fromCenter ? middle : middle - new Vector2(size.X * 0.5f * handle.X, size.Y * 0.5f * handle.Y);
        var center = fromCenter ? middle : anchor + new Vector2(now.X * 0.5f * handle.X, now.Y * 0.5f * handle.Y);
        return new Rect(center - (now * 0.5f), now);
    }
}
