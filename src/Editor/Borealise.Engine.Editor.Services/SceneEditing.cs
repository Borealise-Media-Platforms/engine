// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>Scene queries used by editor views: picking objects under the cursor and their outlines.</summary>
public static class SceneEditing
{
    /// <summary>
    /// Topmost object at <paramref name="world"/>: sprites by their rotated quad (highest sorting order wins, then the
    /// most recently created); objects without sprites within <paramref name="pickRadius"/> of their position.
    /// </summary>
    /// <param name="isVisible">Scene visibility: objects it hides cannot be picked; null picks everything.</param>
    public static GameObject? Pick(Scene scene, Vector2 world, float pickRadius, Func<GameObject, bool>? isVisible = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        GameObject? best = null;
        var bestOrder = int.MinValue;

        foreach (var gameObject in scene.GameObjects)
        {
            if (!gameObject.ActiveInHierarchy || (isVisible is not null && !isVisible(gameObject)))
            {
                continue;
            }

            int order;
            if (gameObject.GetComponent<SpriteRenderer>() is { } sprite)
            {
                if (!SpriteContains(sprite, world))
                {
                    continue;
                }

                order = sprite.SortingOrder;
            }
            else if (Vector2.Distance((Vector2)gameObject.Transform.Position, world) <= pickRadius)
            {
                order = int.MaxValue; // markers for empty objects sit above sprites
            }
            else
            {
                continue;
            }

            if (order >= bestOrder)
            {
                best = gameObject;
                bestOrder = order;
            }
        }

        return best;
    }

    /// <summary>Corners of the sprite's quad in world space: bottom-left, bottom-right, top-right, top-left.</summary>
    public static Vector2[] SpriteCorners(SpriteRenderer sprite)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        float x0 = -sprite.Pivot.X * sprite.Size.X, y0 = -sprite.Pivot.Y * sprite.Size.Y;
        float x1 = x0 + sprite.Size.X, y1 = y0 + sprite.Size.Y;
        var t = sprite.Transform;
        return [(Vector2)t.TransformPoint(new Vector2(x0, y0)), (Vector2)t.TransformPoint(new Vector2(x1, y0)), (Vector2)t.TransformPoint(new Vector2(x1, y1)), (Vector2)t.TransformPoint(new Vector2(x0, y1))];
    }

    public static bool SpriteContains(SpriteRenderer sprite, Vector2 world)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        var scale = sprite.Transform.LossyScale;
        if (scale.X == 0f || scale.Y == 0f)
        {
            return false;
        }

        var local = sprite.Transform.InverseTransformPoint(world);
        var min = -Vector2.Scale(sprite.Pivot, sprite.Size);
        var max = min + sprite.Size;
        return local.X >= MathF.Min(min.X, max.X) && local.X <= MathF.Max(min.X, max.X)
            && local.Y >= MathF.Min(min.Y, max.Y) && local.Y <= MathF.Max(min.Y, max.Y);
    }

    /// <summary>Deletes an object (and children) from the edit scene; immediate because the edit scene never runs.</summary>
    public static void Delete(EditorSession session, GameObject gameObject)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(gameObject);
        Delete(session, [gameObject]);
    }

    /// <summary>Deletes them all in one undo step.</summary>
    public static void Delete(EditorSession session, IReadOnlyList<GameObject> gameObjects)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(gameObjects);
        foreach (var gameObject in gameObjects.Where(o => !o.IsDestroyed)) // one may have gone with its parent
        {
            gameObject.Destroy();
        }

        session.Selection.Prune(session.Scene);
        session.Edited("Delete");
    }

    /// <summary>What an object covers in the 2D view: its sprite, else only the point it stands on.</summary>
    public static Rect Bounds(GameObject gameObject)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        if (gameObject.GetComponent<SpriteRenderer>() is not { } sprite)
        {
            return new Rect((Vector2)gameObject.Transform.Position, Vector2.Zero);
        }

        var corners = SpriteCorners(sprite);
        return Rect.FromMinMax(corners.Aggregate(Vector2.Min), corners.Aggregate(Vector2.Max));
    }

    /// <summary>
    /// The sprites a frame drawn from one corner to the other catches: all it touches, except those larger than it in both
    /// directions: a sky would otherwise come along with every coin in front of it.
    /// Objects that show nothing are not caught: many stand at zero together, and nobody sees what a frame would take there.
    /// </summary>
    public static IReadOnlyList<GameObject> InFrame(Scene scene, Vector2 from, Vector2 to, Func<GameObject, bool>? isVisible = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var (min, max) = (Vector2.Min(from, to), Vector2.Max(from, to));
        return [.. scene.GameObjects.Where(o => o.ActiveInHierarchy && isVisible?.Invoke(o) != false && o.GetComponent<SpriteRenderer>() is not null).Where(o =>
        {
            var bounds = Bounds(o);
            var touches = bounds.Min.X <= max.X && bounds.Max.X >= min.X && bounds.Min.Y <= max.Y && bounds.Max.Y >= min.Y;
            return touches && (bounds.Width <= max.X - min.X || bounds.Height <= max.Y - min.Y);
        })];
    }
}
