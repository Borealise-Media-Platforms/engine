// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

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
    public static GameObject? Pick(Scene scene, Vector2 world, float pickRadius, Func<GameObject, bool>? isVisible = null) =>
        PickAll(scene, world, pickRadius, isVisible, tiles: false) is [var top, ..] ? top : null;

    /// <summary>Everything at <paramref name="world"/>, the topmost first; with <paramref name="tiles"/> also the tilemaps painted there.</summary>
    public static IReadOnlyList<GameObject> PickAll(Scene scene, Vector2 world, float pickRadius, Func<GameObject, bool>? isVisible = null, bool tiles = true)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var found = new List<(GameObject Object, Sorting2D Place)>();
        foreach (var gameObject in scene.GameObjects)
        {
            if (!gameObject.ActiveInHierarchy || (isVisible is not null && !isVisible(gameObject)))
            {
                continue;
            }

            if (gameObject.GetComponent<SpriteRenderer>() is { } sprite)
            {
                if (SpriteContains(sprite, world))
                {
                    found.Add((gameObject, Sorting2D.Of(sprite)));
                }
            }
            else if (Vector2.Distance((Vector2)gameObject.Transform.Position, world) <= pickRadius)
            {
                found.Add((gameObject, new Sorting2D(int.MaxValue, float.NegativeInfinity, null, 0))); // markers for empty objects sit above sprites
            }
            else if (tiles && gameObject.GetComponent<Tilemap>() is { } tilemap && HasSize(gameObject.Transform) && tilemap.WorldToCell(world) is var (x, y) && tilemap.GetTile(x, y) >= 0)
            {
                found.Add((gameObject, Sorting2D.Of(tilemap, new TileCell(x, y, 0))));
            }
        }

        found.Reverse(); // of equals the most recently created first; the sort below keeps that
        var ages = new Dictionary<Guid, int>();
        if (found.Exists(f => f.Place.Group is not null))
        {
            foreach (var gameObject in scene.GameObjects)
            {
                ages[gameObject.Id] = ages.Count;
            }
        }

        // The parts of a group stay together, as they are drawn.
        return [.. found.OrderByDescending(f => f.Place.Order).ThenBy(f => f.Place.Y)
            .ThenByDescending(f => ages.GetValueOrDefault((f.Place.Group?.GameObject ?? f.Object).Id)).ThenByDescending(f => f.Place.Inner).Select(f => f.Object)];
    }

    /// <summary>The object and everything below it.</summary>
    public static IEnumerable<GameObject> Tree(GameObject gameObject)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        return gameObject.Transform.Children.SelectMany(c => Tree(c.GameObject)).Prepend(gameObject);
    }

    /// <summary>What the object itself shows, in its own units: its sprite or its painted tiles; null when neither.</summary>
    public static Rect? OwnRect(GameObject gameObject)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        if (gameObject.GetComponent<SpriteRenderer>() is { } sprite)
        {
            var corner = -Vector2.Scale(sprite.Pivot, sprite.Size);
            return Rect.FromMinMax(Vector2.Min(corner, corner + sprite.Size), Vector2.Max(corner, corner + sprite.Size));
        }

        if (gameObject.GetComponent<Tilemap>() is not { Count: > 0 } tilemap)
        {
            return null;
        }

        var (minX, minY, maxX, maxY) = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        foreach (var cell in tilemap.EnumerateTiles())
        {
            (minX, minY, maxX, maxY) = (Math.Min(minX, cell.X), Math.Min(minY, cell.Y), Math.Max(maxX, cell.X), Math.Max(maxY, cell.Y));
        }

        return Rect.FromMinMax(Vector2.Scale(new Vector2(minX, minY), tilemap.CellSize), Vector2.Scale(new Vector2(maxX + 1, maxY + 1), tilemap.CellSize));
    }

    /// <summary>The upright box in the world around what the object itself shows; null when it shows nothing.</summary>
    public static Rect? OwnBounds(GameObject gameObject) => OwnRect(gameObject) is { } rect ? Around(Corners(rect, gameObject.Transform.LocalToWorldMatrix)) : null;

    /// <summary>The upright box in the world around the object and all that is active below it; null when nothing of it shows.</summary>
    public static Rect? TreeBounds(GameObject gameObject)
    {
        var boxes = Tree(gameObject).Where(o => o == gameObject || o.ActiveInHierarchy).Select(OwnBounds).OfType<Rect>().ToArray();
        return boxes.Length == 0 ? null : boxes.Aggregate(Rect.Union);
    }

    /// <summary>The same in the object's own units, so it turns with it; null when nothing shows or the object has no size to measure in.</summary>
    public static Rect? TreeRect(GameObject gameObject)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        if (!HasSize(gameObject.Transform))
        {
            return null;
        }

        var into = gameObject.Transform.WorldToLocalMatrix;
        var boxes = Tree(gameObject).Where(o => o == gameObject || o.ActiveInHierarchy)
            .Select(o => OwnRect(o) is { } rect ? Around(Corners(rect, into * o.Transform.LocalToWorldMatrix)) : (Rect?)null).OfType<Rect>().ToArray();
        return boxes.Length == 0 ? null : boxes.Aggregate(Rect.Union);
    }

    /// <summary>The middle of what the objects show together, at their depth: where a group of them stands.</summary>
    public static Vector3 Center(IReadOnlyList<GameObject> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        var middle = ObjectGroups.MiddleOf(objects);
        var center = objects.Select(o => TreeBounds(o) ?? new Rect((Vector2)o.Transform.Position, Vector2.Zero)).Aggregate(Rect.Union).Center;
        return new Vector3(center.X, center.Y, middle.Z);
    }

    /// <summary>A rectangle's corners through a matrix: bottom-left, bottom-right, top-right, top-left.</summary>
    public static Vector2[] Corners(Rect rect, Matrix4x4 space) =>
        [.. new[] { rect.Min, new Vector2(rect.Max.X, rect.Min.Y), rect.Max, new Vector2(rect.Min.X, rect.Max.Y) }.Select(p => (Vector2)space.MultiplyPoint3x4(p))];

    private static Rect Around(Vector2[] points) => Rect.FromMinMax(points.Aggregate(Vector2.Min), points.Aggregate(Vector2.Max));

    private static bool HasSize(Transform transform) => transform.LossyScale is { X: not 0f, Y: not 0f, Z: not 0f };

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
