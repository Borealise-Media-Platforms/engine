// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Editor.Shell.Structure;

/// <summary>
/// What the Structure tree shows, as one number: equal numbers mean the same rows, so the tree is rebuilt only when it
/// changes. Also finds the objects a search keeps: the matches and the parents that lead to them.
/// </summary>
internal static class StructureSnapshot
{
    public static int Of(Scene scene, SceneVisibility visibility, Guid? selected, IReadOnlySet<Guid> open, string search)
    {
        var hash = new HashCode();
        hash.Add(scene);
        hash.Add(selected);
        hash.Add(search);
        foreach (var gameObject in scene.GameObjects)
        {
            hash.Add(gameObject.Id);
            hash.Add(gameObject.Name);
            hash.Add(gameObject.ActiveSelf);
            hash.Add(gameObject.Transform.Parent?.GameObject.Id);
            hash.Add(gameObject.Transform.GetSiblingIndex());
            hash.Add(open.Contains(gameObject.Id));
            hash.Add(visibility.IsHiddenSelf(gameObject));
            hash.Add(visibility.IsLockedSelf(gameObject));
            hash.Add(visibility.IsPinned(gameObject));
            hash.Add(gameObject.PersistsAcrossLoads);
            hash.Add(gameObject.Prefab);
        }

        return hash.ToHashCode();
    }

    /// <summary>The objects whose name contains <paramref name="search"/>, with all their parents.</summary>
    public static HashSet<GameObject> Matching(Scene scene, string search)
    {
        var kept = new HashSet<GameObject>();
        foreach (var gameObject in scene.GameObjects.Where(o => !o.IsDestroyed && o.Name.Contains(search, StringComparison.OrdinalIgnoreCase)))
        {
            var transform = gameObject.Transform;
            while (transform is not null && kept.Add(transform.GameObject))
            {
                transform = transform.Parent; // a parent already kept has its own parents kept too
            }
        }

        return kept;
    }
}
