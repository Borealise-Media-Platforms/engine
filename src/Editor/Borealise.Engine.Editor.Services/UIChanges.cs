// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Reflection;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;

namespace Borealise.Engine.Editor.Services;

/// <summary>One change for several elements of a layout: each gets what was changed on the first one and keeps the rest of its own.</summary>
public static class UIChanges
{
    /// <summary>The nearest kind all of the elements are: what they have in common can be changed together.</summary>
    public static Type CommonType(IReadOnlyList<UIElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        var type = elements.Count > 0 ? elements[0].GetType() : typeof(UIElement);
        while (type != typeof(UIElement) && elements.Any(e => !type!.IsInstanceOfType(e)))
        {
            type = type!.BaseType;
        }

        return type!;
    }

    /// <summary>Gives a property of the first target a value, and the others the same change of theirs.</summary>
    /// <param name="targets">The elements, or a style of each.</param>
    /// <param name="part">The side of a margin, or X or Y, that was typed: all get it, also when the first one had that value already.</param>
    public static void Set(IReadOnlyList<object> targets, PropertyInfo property, object? value, int? part = null)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(property);
        if (targets.Count == 0)
        {
            return;
        }

        if (value is List<string> entries)
        {
            foreach (var list in targets.Select(property.GetValue).OfType<List<string>>()) // each has its own, which is filled and not replaced
            {
                List<string> now = [.. entries];
                list.Clear();
                list.AddRange(now);
            }

            return;
        }

        var before = property.GetValue(targets[0]);
        property.SetValue(targets[0], value);
        foreach (var target in targets.Skip(1))
        {
            property.SetValue(target, Merge(before, value, property.GetValue(target), part));
        }
    }

    /// <summary>Whether a part of the value (a side of a margin, X or Y; 0 for the whole of anything else) is not the same on all of the targets.</summary>
    public static bool Differs(IReadOnlyList<object> targets, PropertyInfo property, int part)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(property);
        if (targets.Count < 2)
        {
            return false;
        }

        var first = property.GetValue(targets[0]);
        return targets.Skip(1).Any(t => !Same(first, property.GetValue(t), part));
    }

    private static bool Same(object? a, object? b, int part) => (a, b) switch
    {
        (Thickness x, Thickness y) => Sides(x)[part].Equals(Sides(y)[part]),
        (Vector2 x, Vector2 y) => part == 0 ? x.X.Equals(y.X) : x.Y.Equals(y.Y),
        (List<string> x, List<string> y) => x.SequenceEqual(y),
        (string or null, string or null) => (a as string ?? "") == (b as string ?? ""),
        _ => Equals(a, b),
    };

    private static object? Merge(object? before, object? after, object? own, int? part)
    {
        switch (before, after, own)
        {
            case (Thickness b, Thickness a, Thickness o):
                var (was, now, mine) = (Sides(b), Sides(a), Sides(o));
                for (var i = 0; i < 4; i++)
                {
                    mine[i] = was[i].Equals(now[i]) && part != i ? mine[i] : now[i];
                }

                return new Thickness(mine[0], mine[1], mine[2], mine[3]);
            case (Vector2 b, Vector2 a, Vector2 o):
                return new Vector2(a.X.Equals(b.X) && part != 0 ? o.X : a.X, a.Y.Equals(b.Y) && part != 1 ? o.Y : a.Y);
            default:
                return after;
        }
    }

    private static float[] Sides(Thickness t) => [t.Left, t.Top, t.Right, t.Bottom];
}
