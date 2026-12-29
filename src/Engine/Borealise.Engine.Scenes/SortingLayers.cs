// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine;

/// <summary>One of the project's layers for drawing 2D things over each other.</summary>
/// <param name="Id">What scenes keep; it never changes and is not used again. 0 is Default.</param>
/// <param name="SortByY">Of things with the same order on it, what stands lower is drawn over what stands higher: for games seen from above.</param>
public sealed record SortingLayer(int Id, string Name, bool SortByY = false);

/// <summary>
/// The layers sprites, tilemaps and 2D particles are drawn on, from the farthest to the nearest (Project Settings &gt; Drawing layers). The layer
/// decides first, then the sorting order. With Default alone the order is all there is.
/// </summary>
public sealed class SortingLayers
{
    public const int Most = 64;

    /// <summary>The highest sorting order, and with a minus the lowest, once there is more than one layer: what goes beyond counts as this.</summary>
    public const int MostOrder = 32767;

    private const int Room = 65536; // between two layers
    private static readonly SortingLayer Default = new(0, "Default");
    private readonly Dictionary<int, (int At, bool SortByY)> _byId = [];

    public SortingLayers()
        : this([])
    {
    }

    /// <param name="layers">From the farthest to the nearest; without a Default (0) it comes first.</param>
    public SortingLayers(IEnumerable<SortingLayer> layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        var all = layers.DistinctBy(l => l.Id).Take(Most).ToList();
        if (all.TrueForAll(l => l.Id != 0))
        {
            all.Insert(0, Default);
        }

        All = all;
        var middle = all.FindIndex(l => l.Id == 0);
        for (var i = 0; i < all.Count; i++)
        {
            _byId[all[i].Id] = (i - middle, all[i].SortByY);
        }
    }

    /// <summary>From the farthest to the nearest.</summary>
    public IReadOnlyList<SortingLayer> All { get; }

    /// <summary>The number of a layer, for <c>SortingLayer</c> of a component.</summary>
    /// <exception cref="ArgumentException">There is no layer of that name.</exception>
    public int this[string name] => All.FirstOrDefault(l => l.Name == name)?.Id
        ?? throw new ArgumentException($"There is no sorting layer '{name}'. The project has: {string.Join(", ", All.Select(l => l.Name))}.", nameof(name));

    /// <summary>
    /// Layer and order as one number: higher is drawn over lower. Default's orders stay as they are. A layer that is gone counts as Default.
    /// </summary>
    public int Place(int layer, int order) => All.Count == 1 ? order : (Of(layer).At * Room) + Math.Clamp(order, -MostOrder, MostOrder);

    public bool SortsByY(int layer) => Of(layer).SortByY;

    /// <summary>All the numbers <see cref="Place"/> gives for the layers from one to another, whichever of them is nearer.</summary>
    public (int From, int To) Between(int layer, int other)
    {
        var (low, high) = (Math.Min(Of(layer).At, Of(other).At), Math.Max(Of(layer).At, Of(other).At));
        return (low == Of(All[0].Id).At ? int.MinValue : (low * Room) - MostOrder, high == Of(All[^1].Id).At ? int.MaxValue : (high * Room) + MostOrder);
    }

    private (int At, bool SortByY) Of(int layer) => _byId.TryGetValue(layer, out var found) ? found : _byId[0];
}
