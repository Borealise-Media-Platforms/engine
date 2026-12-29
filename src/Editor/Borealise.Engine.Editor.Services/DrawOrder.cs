// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Particles;

namespace Borealise.Engine.Editor.Services;

public enum OrderStep
{
    Forward,
    Backward,
    Front,
    Back,
}

/// <summary>
/// Which of the 2D things is drawn over which: their sorting orders. Only the chosen objects change, never the rest of the scene,
/// whose numbers a game's scripts may count on, and only within their layer; an object and all below it move together and keep their order among themselves.
/// </summary>
public static class DrawOrder
{
    /// <summary>The components below <paramref name="gameObject"/> (and its own) that have a place in the order.</summary>
    public static bool Draws(GameObject gameObject)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        return SceneEditing.Tree(gameObject).Any(o => o.Components.Any(IsDrawn));
    }

    /// <summary>
    /// Forward and Backward pass the next thing the objects overlap (of all things when they overlap none); equal numbers count as
    /// in the way, since nothing says which of them is drawn first. Where the next gap is too small for all of them, they pass that one too.
    /// </summary>
    /// <returns>False when they are already there.</returns>
    public static bool Move(Scene scene, IReadOnlyList<GameObject> objects, OrderStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(objects);
        var moving = objects.SelectMany(SceneEditing.Tree).Distinct().ToHashSet();
        var others = scene.GameObjects.Where(o => o.ActiveInHierarchy && !moving.Contains(o)).ToArray();
        int LayerOf(Component thing) => scene.SortingLayers.Place(Get(thing)!.Value.Layer, 0);

        // A part of a group moves inside it, a whole group moves itself; and everything only among what is on its layer.
        var mine = moving.SelectMany(o => o.Components).Where(IsDrawn)
            .Select(c => SortingGroup2D.Of(c.GameObject) is not { } group ? (Thing: c, Inside: null) : moving.Contains(group.GameObject) ? (Thing: group, Inside: null) : (Thing: c, Inside: group))
            .Distinct().GroupBy(m => (m.Inside, Layer: LayerOf(m.Thing))).ToArray();
        var moved = false;
        foreach (var together in mine)
        {
            var inside = together.Key.Inside;
            int[] Orders(IEnumerable<GameObject> of) => [.. of.SelectMany(o => o.Components).Where(IsDrawn)
                .Select(c => SortingGroup2D.Of(c.GameObject) is var group && group == inside ? c : inside is null ? group : null)
                .OfType<Component>().Distinct().Where(c => LayerOf(c) == together.Key.Layer).Select(c => OrderOf(c)!.Value)];
            Component[] things = [.. together.Select(m => m.Thing)];
            var by = By(things, Orders, others, objects, step);
            foreach (var thing in things)
            {
                Set(thing, OrderOf(thing)!.Value + by);
            }

            moved |= by != 0;
        }

        return moved;
    }

    private static int By(Component[] mine, Func<IEnumerable<GameObject>, int[]> orders, GameObject[] others, IReadOnlyList<GameObject> objects, OrderStep step)
    {
        var (low, high) = (mine.Min(c => OrderOf(c)!.Value), mine.Max(c => OrderOf(c)!.Value));
        var all = orders(others);
        if (all.Length == 0)
        {
            return 0;
        }

        if (step is OrderStep.Forward or OrderStep.Backward)
        {
            var places = objects.Select(SceneEditing.TreeBounds).OfType<Rect>().ToArray();
            var near = orders(others.Where(o => SceneEditing.OwnBounds(o) is { } bounds && places.Any(p => p.Overlaps(bounds))));
            all = near.Length > 0 ? near : all;
        }

        return step switch
        {
            OrderStep.Front => low > all.Max() ? 0 : all.Max() + 1 - low,
            OrderStep.Back => high < all.Min() ? 0 : all.Min() - 1 - high,
            OrderStep.Forward => Past(all, low, high),
            _ => -Past([.. all.Select(o => -o)], -high, -low),
        };
    }

    private static int Past(int[] others, int low, int high)
    {
        var ahead = others.Where(o => o >= low).ToArray();
        if (ahead.Length == 0)
        {
            return 0;
        }

        var to = ahead.Min() + 1;
        while (ahead.Where(o => o >= to && o <= to + (high - low)).ToArray() is { Length: > 0 } inTheWay)
        {
            to = inTheWay.Max() + 1;
        }

        return to - low;
    }

    private static bool IsDrawn(Component component) => component is not SortingGroup2D && Get(component) is not null;

    private static int? OrderOf(Component component) => Get(component)?.Order;

    private static (int Layer, int Order)? Get(Component component) => component switch
    {
        SpriteRenderer sprite => (sprite.SortingLayer, sprite.SortingOrder),
        Tilemap tilemap => (tilemap.SortingLayer, tilemap.SortingOrder),
        ParticleSystem particles => (particles.Settings.Renderer.SortingLayer, particles.Settings.Renderer.SortingOrder),
        SortingGroup2D group => (group.SortingLayer, group.SortingOrder),
        _ => null,
    };

    private static void Set(Component component, int order)
    {
        switch (component)
        {
            case SpriteRenderer sprite:
                sprite.SortingOrder = order;
                break;
            case Tilemap tilemap:
                tilemap.SortingOrder = order;
                break;
            case SortingGroup2D group:
                group.SortingOrder = order;
                break;
            case ParticleSystem particles:
                particles.Settings.Renderer.SortingOrder = order;
                break;
        }
    }
}
