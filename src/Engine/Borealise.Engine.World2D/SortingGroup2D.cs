// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>
/// Everything below this object is drawn as one thing: a character of many sprites has one place among the others, and nothing gets between its
/// parts. Among themselves the parts have their own layers and orders. Of a group in a group only the outer one counts.
/// </summary>
[ComponentId("Borealise.Engine.SortingGroup2D")]
public sealed class SortingGroup2D : Component
{
    /// <summary>The layer all of it is on.</summary>
    [SerializeField]
    [SortingLayer]
    public int SortingLayer { get; set; }

    [SerializeField]
    public int SortingOrder { get; set; }

    /// <summary>On a layer sorted by Y: how far above the object's position its feet are (below: negative).</summary>
    [SerializeField]
    public float SortingOffset { get; set; }

    /// <summary>The group a thing is drawn with: the outermost one above it, or its own.</summary>
    public static SortingGroup2D? Of(GameObject thing)
    {
        ArgumentNullException.ThrowIfNull(thing);
        if (thing.Scene.World.Pool<SortingGroup2D>().Components.Length == 0)
        {
            return null; // asked for every sprite of every frame
        }

        SortingGroup2D? found = null;
        for (var at = thing.Transform; at is not null; at = at.Parent)
        {
            found = at.GetComponent<SortingGroup2D>() is { IsActiveAndEnabled: true } group ? group : found;
        }

        return found;
    }
}

/// <summary>Where a 2D thing is drawn among the others: its layer and order as one number, then Y, then the place inside its group.</summary>
/// <param name="Order"><see cref="SortingLayers.Place"/>; higher is drawn over lower.</param>
/// <param name="Y">Lower is drawn over higher; 0 on a layer that does not sort by it.</param>
/// <param name="Group">The group it is a part of.</param>
/// <param name="Inner">Its own layer and order, among the parts of the group.</param>
public readonly record struct Sorting2D(int Order, float Y, SortingGroup2D? Group, int Inner)
{
    public static Sorting2D Of(SpriteRenderer sprite)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        return Of(sprite, sprite.SortingLayer, sprite.SortingOrder, sprite.SortingOffset);
    }

    /// <param name="row">A cell: on a layer sorted by Y every row stands where its bottom is.</param>
    public static Sorting2D Of(Tilemap tilemap, TileCell row)
    {
        ArgumentNullException.ThrowIfNull(tilemap);
        var place = Of(tilemap, tilemap.SortingLayer, tilemap.SortingOrder, tilemap.SortingOffset);
        return place.Group is null && tilemap.GameObject.Scene.SortingLayers.SortsByY(tilemap.SortingLayer)
            ? place with { Y = tilemap.CellToWorld(row.X, row.Y).Y + Up(tilemap, tilemap.SortingOffset) } : place;
    }

    /// <summary>Of anything else that has a layer and an order.</summary>
    public static Sorting2D Of(Component thing, int layer, int order, float offset = 0f)
    {
        ArgumentNullException.ThrowIfNull(thing);
        var layers = thing.GameObject.Scene.SortingLayers;
        float Y(Component of, int on, float by) => layers.SortsByY(on) ? of.Transform.Position.Y + Up(of, by) : 0f;
        return SortingGroup2D.Of(thing.GameObject) is { } group
            ? new Sorting2D(layers.Place(group.SortingLayer, group.SortingOrder), Y(group, group.SortingLayer, group.SortingOffset), group, layers.Place(layer, order))
            : new Sorting2D(layers.Place(layer, order), Y(thing, layer, offset), null, 0);
    }

    private static float Up(Component of, float offset) => offset == 0f ? 0f : offset * MathF.Abs(of.Transform.LossyScale.Y);
}
