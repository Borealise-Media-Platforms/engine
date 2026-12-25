// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// The selected objects, tracked by id so the same ones stay selected when switching between the edit scene and its Play Mode
/// copy; or one asset. The object selected last is the first among them: the panels show it and the handles stand on it.
/// </summary>
public sealed class Selection
{
    private readonly List<Guid> _ids = [];

    /// <summary>The object selected last. Selecting an object clears <see cref="Asset"/> and vice versa.</summary>
    public Guid? Id => _ids.Count > 0 ? _ids[^1] : null;

    /// <summary>All selected objects, in the order they were selected.</summary>
    public IReadOnlyList<Guid> Ids => _ids;

    /// <summary>Changes with every change of the selected objects.</summary>
    public int Version { get; private set; }

    /// <summary>Selected asset GUID (Project panel).</summary>
    public Guid? Asset { get; private set; }

    public void Select(GameObject? gameObject) => Select(gameObject is null ? [] : [gameObject]);

    /// <summary>Selects exactly these; the last one is the one shown.</summary>
    public void Select(IEnumerable<GameObject> gameObjects)
    {
        ArgumentNullException.ThrowIfNull(gameObjects);
        Guid[] ids = [.. gameObjects.Select(o => o.Id).Distinct()];
        _ids.Clear();
        _ids.AddRange(ids);
        Asset = null;
        Version++;
    }

    /// <summary>Adds these to the selection; the last one becomes the one shown.</summary>
    public void Add(IEnumerable<GameObject> gameObjects)
    {
        ArgumentNullException.ThrowIfNull(gameObjects);
        foreach (var id in gameObjects.Select(o => o.Id).ToArray())
        {
            _ids.Remove(id);
            _ids.Add(id);
        }

        Asset = null;
        Version++;
    }

    /// <summary>Ctrl+click: takes the object out if it is selected, else adds it.</summary>
    public void Toggle(GameObject gameObject)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        if (_ids.Remove(gameObject.Id))
        {
            Version++;
        }
        else
        {
            Add([gameObject]);
        }
    }

    public void SelectAsset(Guid? asset)
    {
        Clear();
        Asset = asset;
    }

    public void Clear()
    {
        _ids.Clear();
        Asset = null;
        Version++;
    }

    /// <summary>Forgets objects that are no longer in <paramref name="scene"/>.</summary>
    public void Prune(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (_ids.RemoveAll(id => scene.FindById(id) is not { IsDestroyed: false }) > 0)
        {
            Version++;
        }
    }

    /// <summary>The object selected last, if it is in <paramref name="scene"/>.</summary>
    public GameObject? Resolve(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        return Id is { } id && scene.FindById(id) is { IsDestroyed: false } gameObject ? gameObject : null;
    }

    public IReadOnlyList<GameObject> ResolveAll(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        return [.. _ids.Select(scene.FindById).OfType<GameObject>().Where(o => !o.IsDestroyed)];
    }

    public bool IsSelected(GameObject gameObject) => gameObject is not null && _ids.Contains(gameObject.Id);
}
