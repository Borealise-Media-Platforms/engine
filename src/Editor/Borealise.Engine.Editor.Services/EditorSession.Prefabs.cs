// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Assets;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Services;

/// <summary>What waits under a prefab that is open by itself: the scene, or the prefab it was opened from.</summary>
public sealed class HeldScene
{
    internal HeldScene(string? path, bool isPrefab, string text, string? saved, bool dirty, UndoHistory history, DiskFile disk, IReadOnlyList<Guid> selected, Dictionary<string, (string Old, string New)> written) =>
        (Path, IsPrefab, Text, Saved, WasDirty, History, Disk, Selected, Written) = (path, isPrefab, text, saved, dirty, history, disk, selected, written);

    /// <summary>Relative to Assets; null for a scene that was never saved.</summary>
    public string? Path { get; private set; }

    public bool IsPrefab { get; }

    /// <summary>What it is now: its copies follow the prefab that is open.</summary>
    public string Text { get; private set; }

    /// <summary>It has changes its file does not.</summary>
    public bool IsDirty => Saved is null ? WasDirty || Text != History.Snapshot : Text != Saved;

    public string Name => Path is null ? "Untitled" : System.IO.Path.GetFileNameWithoutExtension(Path);

    internal string? Saved { get; private set; }

    internal bool WasDirty { get; }

    internal UndoHistory History { get; }

    internal DiskFile Disk { get; }

    internal IReadOnlyList<Guid> Selected { get; }

    /// <summary>For a prefab: the files written since it was opened.</summary>
    internal Dictionary<string, (string Old, string New)> Written { get; }

    /// <summary>Its copies changed. A prefab's file is changed with them, a scene's when it is saved.</summary>
    internal void Take(string text) => (Text, Saved) = (text, IsPrefab ? text : Saved);

    internal void Moved(string from, string to) => Path = Path is { } path && EditorFiles.After(path, from, to) is { } now ? now : Path;
}

public sealed partial class EditorSession
{
    private readonly List<HeldScene> _below = [];
    private Dictionary<string, (string Old, string New)> _written = []; // by the prefab that is open: undone together in what is under it
    private Guid _root;

    /// <summary>A prefab is open by itself: <see cref="Scene"/> holds it alone, and saving updates its copies.</summary>
    public bool InPrefab => _below.Count > 0;

    /// <summary>The prefab that is open by itself.</summary>
    public Guid PrefabGuid { get; private set; }

    /// <summary>The scene, then the prefabs opened from it, one from another; not the one that is open.</summary>
    public IReadOnlyList<HeldScene> Below => _below;

    /// <summary>The scene the game starts with and the editor comes back to.</summary>
    public string? SceneBelow => InPrefab ? _below[0].Path : ScenePath;

    /// <summary>How many copies the last save of a prefab changed, and in how many files.</summary>
    public (int Copies, int Files) LastSaved { get; private set; }

    /// <summary>
    /// Opens a prefab by itself over what is open now, which waits as it is (<see cref="LeavePrefab"/>). A prefab that is open must
    /// be saved before another is opened from it.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is no prefab, is open already, or the open one has unsaved changes.</exception>
    /// <exception cref="SerializationException">Its file cannot be read.</exception>
    public SceneLoadResult OpenPrefab(Guid prefab)
    {
        if (Assets.Get(prefab) is not { Type: AssetTypes.Prefab } record)
        {
            throw new InvalidOperationException("This prefab no longer exists.");
        }

        if (InPrefab && (PrefabGuid == prefab || _below.Any(b => b.IsPrefab && b.Path == record.Path)))
        {
            throw new InvalidOperationException($"{record.Path} is open already. Press Back to get to it.");
        }

        if (InPrefab && IsDirty)
        {
            throw new InvalidOperationException("Save the prefab that is open first.");
        }

        string json;
        try
        {
            json = File.ReadAllText(Assets.FullPath(prefab));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SerializationException(record.Path, ex.Message, [], ex);
        }

        var result = Serializer.Deserialize(json, record.Path);
        if (result.Scene.RootObjects is not [var root])
        {
            throw new InvalidOperationException($"'{record.Path}' must have exactly one root object.");
        }

        History.Commit();
        var text = Capture();
        _below.Add(new HeldScene(ScenePath, InPrefab, text, _savedSnapshot, IsDirty, History, Disk, [.. Selection.Ids], _written));
        (_written, _root, PrefabGuid) = ([], root.Id, prefab);
        LastLoadDiagnostics = result.Diagnostics;
        PrefabLinks.Remember(this, result.Scene);
        (History, Disk) = (new UndoHistory(Capture, Restore, History.Capacity), new DiskFile());
        Disk.Took(Assets.FullPath(prefab), json);
        Enter(result.Scene, record.Path);
        Selection.Select(Scene.FindById(_root));
        return result;
    }

    /// <summary>
    /// Goes back to what the prefab was opened from; what is not saved in the prefab is gone. All its saves are one undo step there.
    /// </summary>
    public void LeavePrefab()
    {
        if (!InPrefab)
        {
            return;
        }

        Preview.PutBack();
        var (held, written) = (_below[^1], _written);
        _below.RemoveAt(_below.Count - 1);
        (ScenePath, History, Disk, _savedSnapshot, _written) = (held.Path, held.History, held.Disk, held.Saved, held.Written);
        PrefabGuid = held.IsPrefab && held.Path is { } path && Assets.TryGetGuid(path, out var guid) ? guid : Guid.Empty;
        Restore(held.Text);
        _root = InPrefab && Scene.RootObjects is [var root, ..] ? root.Id : Guid.Empty;
        IsDirty = held.IsDirty;
        Selection.Select(held.Selected.Select(Scene.FindById).OfType<GameObject>());

        var changed = written.Where(w => w.Value.Old != w.Value.New).ToDictionary();
        if (changed.Count > 0 || held.Text != History.Snapshot)
        {
            var (old, now) = (changed.ToDictionary(c => c.Key, c => c.Value.Old), changed.ToDictionary(c => c.Key, c => c.Value.New));
            Wrote(old, now);
            History.CommitWith("Edit Prefab", () => PrefabLinks.PutBack(this, now, old), () => PrefabLinks.PutBack(this, old, now));
        }
    }

    /// <summary>Files of the project got another text with a prefab: what is open takes note of its own.</summary>
    internal void Wrote(IReadOnlyDictionary<string, string> old, IReadOnlyDictionary<string, string> now)
    {
        if (!InPrefab)
        {
            return;
        }

        foreach (var (path, text) in now)
        {
            _written[path] = (_written.TryGetValue(path, out var before) ? before.Old : old[path], text);
            if (path == ScenePath)
            {
                Disk.Took(Project.ResolveAsset(path), text);
                _savedSnapshot = Serializer.Serialize(Serializer.Deserialize(text, path).Scene);
            }

            foreach (var below in _below.Where(b => b.IsPrefab && b.Path == path))
            {
                below.Disk.Took(Project.ResolveAsset(path), text);
            }
        }
    }

    /// <summary>What is put beside the prefab that is open goes into it.</summary>
    private void KeepOneRoot()
    {
        if (!InPrefab || Scene.RootObjects.Count < 2)
        {
            return;
        }

        var root = Scene.FindById(_root) is { IsDestroyed: false } first && first.Transform.Parent is null ? first : Scene.RootObjects[0];
        foreach (var other in Scene.RootObjects.Where(o => o != root).ToList())
        {
            other.Transform.SetParent(root.Transform);
        }
    }

    /// <summary>Makes a variant of a prefab: a prefab of its own that follows it wherever nothing else was chosen in the variant.</summary>
    /// <exception cref="InvalidOperationException">The prefab is gone.</exception>
    /// <exception cref="SerializationException">The prefab's file cannot be read.</exception>
    public Guid CreateVariant(Guid prefab, string relativePath) =>
        Assets.WriteText(relativePath, PrefabLinks.NewVariant(this, prefab, Path.GetFileNameWithoutExtension(relativePath)));
}
