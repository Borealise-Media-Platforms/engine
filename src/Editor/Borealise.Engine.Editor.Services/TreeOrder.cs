// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Editor.Services;

/// <summary>Where objects are put next to another one in the tree.</summary>
public enum TreePlace
{
    Before,
    Inside,

    /// <summary>The first among its children, above those it has.</summary>
    InsideFirst,
    After,
}

/// <summary>Changing the order and the parents of objects in the Structure tree. The place in the world stays.</summary>
public static class TreeOrder
{
    /// <summary>Whether there is anything to put there: an object cannot go into itself or what is under it.</summary>
    /// <param name="target">The object it is put next to or into; null: the end of the scene.</param>
    public static bool CanMove(IReadOnlyList<GameObject> objects, GameObject? target, TreePlace place)
    {
        ArgumentNullException.ThrowIfNull(objects);
        if (objects.Count == 0)
        {
            return false;
        }

        for (var above = ParentAt(target, place); above is not null; above = above.Parent)
        {
            if (objects.Any(o => o.Transform == above))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Puts the objects there, in the order the tree shows them; those under another of them go along with it. False when
    /// nothing changed.
    /// </summary>
    public static bool Move(IReadOnlyList<GameObject> objects, GameObject? target, TreePlace place)
    {
        ArgumentNullException.ThrowIfNull(objects);
        var moved = InTreeOrder(GroupDrag.TopLevel(objects));
        if (!CanMove(moved, target, place))
        {
            return false;
        }

        var parent = ParentAt(target, place);
        var scene = moved[0].Scene;
        var before = Siblings(scene, parent);
        var staying = before.Where(o => !moved.Contains(o)).ToList();
        // Next to one that moves itself: where the ones that stay leave a gap for it.
        var at = place switch
        {
            TreePlace.Before => before.TakeWhile(o => o != target).Count(o => !moved.Contains(o)),
            TreePlace.After when target is not null => before.TakeWhile(o => o != target).Count(o => !moved.Contains(o)) + (moved.Contains(target) ? 0 : 1),
            TreePlace.InsideFirst => 0,
            _ => staying.Count,
        };
        List<GameObject> wanted = [.. staying.Take(at), .. moved, .. staying.Skip(at)];
        if (wanted.SequenceEqual(before))
        {
            return false;
        }

        foreach (var one in moved)
        {
            one.Transform.SetParent(parent);
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            wanted[i].Transform.SetSiblingIndex(i);
        }

        return true;
    }

    /// <summary>The objects from the top of the tree to its bottom.</summary>
    public static IReadOnlyList<GameObject> InTreeOrder(IReadOnlyList<GameObject> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        return objects.Count < 2 ? objects : [.. objects.Select(o => (Object: o, Path: PathOf(o))).Order(Comparer<(GameObject Object, int[] Path)>.Create((a, b) => a.Path.AsSpan().SequenceCompareTo(b.Path))).Select(o => o.Object)];
    }

    private static int[] PathOf(GameObject gameObject)
    {
        var path = new List<int>();
        for (var at = gameObject.Transform; at is not null; at = at.Parent)
        {
            path.Add(at.GetSiblingIndex());
        }

        path.Reverse();
        return [.. path];
    }

    private static Transform? ParentAt(GameObject? target, TreePlace place) =>
        place is TreePlace.Inside or TreePlace.InsideFirst ? target?.Transform : target?.Transform.Parent;

    private static List<GameObject> Siblings(Scene scene, Transform? parent) =>
        parent is null ? [.. scene.RootObjects] : [.. parent.Children.Select(c => c.GameObject)];
}
