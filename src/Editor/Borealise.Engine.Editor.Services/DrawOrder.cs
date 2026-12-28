// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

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
/// whose numbers a game's scripts may count on; an object and all below it move together and keep their order among themselves.
/// </summary>
public static class DrawOrder
{
    /// <summary>The components below <paramref name="gameObject"/> (and its own) that have a place in the order.</summary>
    public static bool Draws(GameObject gameObject)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        return SceneEditing.Tree(gameObject).Any(o => o.Components.Any(c => OrderOf(c) is not null));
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
        var mine = moving.SelectMany(o => o.Components).Where(c => OrderOf(c) is not null).ToArray();
        if (mine.Length == 0)
        {
            return false;
        }

        var (low, high) = (mine.Min(c => OrderOf(c)!.Value), mine.Max(c => OrderOf(c)!.Value));
        var others = scene.GameObjects.Where(o => o.ActiveInHierarchy && !moving.Contains(o)).ToArray();
        int[] Orders(IEnumerable<GameObject> of) => [.. of.SelectMany(o => o.Components).Select(OrderOf).OfType<int>()];
        var all = Orders(others);
        if (all.Length == 0)
        {
            return false;
        }

        if (step is OrderStep.Forward or OrderStep.Backward)
        {
            var places = objects.Select(SceneEditing.TreeBounds).OfType<Rect>().ToArray();
            var near = Orders(others.Where(o => SceneEditing.OwnBounds(o) is { } bounds && places.Any(p => p.Overlaps(bounds))));
            all = near.Length > 0 ? near : all;
        }

        var by = step switch
        {
            OrderStep.Front => low > all.Max() ? 0 : all.Max() + 1 - low,
            OrderStep.Back => high < all.Min() ? 0 : all.Min() - 1 - high,
            OrderStep.Forward => Past(all, low, high),
            _ => -Past([.. all.Select(o => -o)], -high, -low),
        };
        foreach (var component in mine)
        {
            Set(component, OrderOf(component)!.Value + by);
        }

        return by != 0;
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

    private static int? OrderOf(Component component) => component switch
    {
        SpriteRenderer sprite => sprite.SortingOrder,
        Tilemap tilemap => tilemap.SortingOrder,
        ParticleSystem particles => particles.Settings.Renderer.SortingOrder,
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
            case ParticleSystem particles:
                particles.Settings.Renderer.SortingOrder = order;
                break;
        }
    }
}
