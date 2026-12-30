// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Borealise.Engine.Assets;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// The scene being edited: which file it came from, whether it has unsaved changes, and what is selected.
/// The edit scene never runs; Play Mode works on a copy (<see cref="PlayModeController"/>).
/// </summary>
public sealed partial class EditorSession
{
    public EditorSession(GameProject project, ComponentRegistry registry, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(registry);
        Project = project;
        Registry = registry;
        Assets = AssetDatabase.OpenForEditing(project.AssetsDirectory, Path.Combine(project.RootDirectory, "Library"), Borealise.Engine.Build.EngineImporters.All());
        Serializer = new SceneSerializer(registry, Assets);
        Prefabs = new PrefabProvider(Serializer, Assets, logger ?? NullLogger.Instance);
        _logger = logger ?? NullLogger.Instance;
        Scene = CreateDefaultScene("Untitled");
        History = new UndoHistory(Capture, Restore);
        History.Reset();
    }

    /// <summary>The project's assets in editing mode (creates metas, imports, caches in Library/).</summary>
    public AssetDatabase Assets { get; }

    public PrefabProvider Prefabs { get; }

    // Typed loosely so a 2D project's session never loads world.3d's assembly (created on first use, 3D projects only).
    private readonly ILogger _logger;
    private object? _modelAnimations;

    /// <summary>Animation clips of imported models for scenes of a 3D project (lives as long as the session's asset database).</summary>
    public ModelAnimationProvider ModelAnimations => (ModelAnimationProvider)(_modelAnimations ??= new ModelAnimationProvider(Assets, _logger));

    /// <summary>Gives a scene the services of the project's world: its layers for drawing, and model animations and mesh data in 3D projects.</summary>
    public void AttachWorldServices(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        scene.SortingLayers = Project.Sorting.ToLayers();
        if (Project.Profile == Modules.ProjectProfile.ThreeD)
        {
            AttachModelServices(scene);
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] // keeps world.3d's types out of 2D sessions
    private void AttachModelServices(Scene scene)
    {
        scene.ModelAnimations = ModelAnimations;
        scene.MeshData = ModelAnimations;
    }

    public GameProject Project { get; }

    public ComponentRegistry Registry { get; }

    public SceneSerializer Serializer { get; }

    public Scene Scene { get; private set; }

    /// <summary>Path relative to Assets, or null for a scene that was never saved.</summary>
    public string? ScenePath { get; private set; }

    public bool IsDirty { get; private set; }

    /// <summary>The open scene's file as the editor last saw it.</summary>
    public DiskFile Disk { get; private set; } = new();

    private string? _savedSnapshot;

    public Selection Selection { get; } = new();

    /// <summary>Undo/redo of edits to <see cref="Scene"/>; reset when a scene is created or opened.</summary>
    public UndoHistory History { get; private set; }

    /// <summary>Diagnostics from the most recent <see cref="OpenScene"/>.</summary>
    public IReadOnlyList<SerializationDiagnostic> LastLoadDiagnostics { get; private set; } = [];

    /// <summary>Raised after the edit scene is replaced (new or opened).</summary>
    public event Action? SceneReplaced;

    public string DisplayName => (ScenePath is null ? Scene.Name : Path.GetFileName(ScenePath)) + (IsDirty ? "*" : "");

    public void MarkDirty() => IsDirty = true;

    /// <summary>A moment of a cutscene shown in the scene.</summary>
    public CutscenePreview Preview { get; } = new();

    /// <summary>The scene as it is saved. Whatever writes, copies or plays the scene takes it from here: a cutscene that is looked at is put back first.</summary>
    public string Capture()
    {
        Preview.PutBack();
        return Serializer.Serialize(Scene);
    }

    /// <summary>Records an edit for undo and marks the scene unsaved.</summary>
    public void Edited(string label)
    {
        KeepOneRoot();
        IsDirty = true;
        History.MarkChanged(label);
    }

    /// <summary>Runs a change of the scene; one that throws leaves the scene as it was before it.</summary>
    public void Try(string label, Action change)
    {
        if (History.UndoLabel != label)
        {
            History.Commit(); // what was changed before is a step of its own
        }

        var before = Capture();
        try
        {
            change();
        }
        catch
        {
            if (Capture() != before)
            {
                Restore(before);
            }

            throw;
        }
    }

    /// <summary>New scene with a camera, like a fresh project template.</summary>
    public void NewScene(string name = "Untitled")
    {
        Replace(CreateDefaultScene(name), null);
    }

    /// <exception cref="SerializationException">Unreadable scene file.</exception>
    public SceneLoadResult OpenScene(string relativePath)
    {
        string json;
        try
        {
            json = File.ReadAllText(Project.ResolveAsset(relativePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new SerializationException(relativePath, ex.Message, [], ex);
        }

        var result = Serializer.Deserialize(json, relativePath);
        LastLoadDiagnostics = result.Diagnostics;
        PrefabLinks.Remember(this, result.Scene);
        Replace(result.Scene, relativePath);
        Disk.Took(Project.ResolveAsset(relativePath), json);
        return result;
    }

    /// <summary>Saves to <paramref name="relativePath"/>, or to the current path. The file is replaced atomically.</summary>
    /// <exception cref="InvalidOperationException">No path given and the scene was never saved.</exception>
    /// <exception cref="ArgumentException">The path escapes the Assets folder.</exception>
    public void SaveScene(string? relativePath = null)
    {
        relativePath ??= ScenePath ?? throw new InvalidOperationException("The scene has no file yet; choose a path.");

        // Written atomically (temp file + swap) and indexed, so the scene gets a GUID like any other asset.
        History.Commit();
        var json = Capture();
        if (InPrefab)
        {
            if (relativePath != ScenePath)
            {
                throw new InvalidOperationException("A prefab is open: it is saved to its own file. Press Back to save the scene.");
            }

            LastSaved = PrefabLinks.SaveOpen(this, PrefabGuid, json);
            json = File.ReadAllText(Project.ResolveAsset(relativePath));
        }
        else
        {
            Assets.WriteText(relativePath, json);
        }

        Disk.Took(Project.ResolveAsset(relativePath), json);
        ScenePath = relativePath;
        IsDirty = false;
        _savedSnapshot = InPrefab ? History.Snapshot : json;
    }

    /// <summary>The assets the project file names by their path: without one of them the project does not open.</summary>
    public IEnumerable<string> GameAssets => new[] { Project.StartupScene, Project.Window.Icon, Project.SplashScreen.Logo, Project.SplashScreen.BackgroundImage, Project.LoadingScreen.Logo, Project.LoadingScreen.Font }
        .OfType<string>().Where(p => p.Length > 0);

    /// <summary>
    /// A file or folder of Assets was renamed or moved (paths relative to Assets): the open scene is saved to its new place from
    /// now on, and the project keeps its start scene, its icon and what else it names by a path.
    /// </summary>
    /// <exception cref="IOException">The project file cannot be written.</exception>
    public void FileMoved(string from, string to)
    {
        if (ScenePath is { } open && EditorFiles.After(open, from, to) is { } now)
        {
            ScenePath = now;
        }

        foreach (var below in _below)
        {
            below.Moved(from, to);
        }

        if (GameAssets.Any(path => EditorFiles.After(path, from, to) is not null))
        {
            Project.SaveMovedAssets(path => EditorFiles.After(path, from, to));
        }
    }

    /// <summary>Swaps in the scene rebuilt after a script reload; file, unsaved-changes state and selection are kept.</summary>
    public void ReplaceAfterScriptReload(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        scene.Prefabs = Prefabs;
        scene.TextAssets = Prefabs;
        AttachWorldServices(scene);
        Scene = scene;
        SceneReplaced?.Invoke();
    }

    /// <summary>Saves <paramref name="root"/> and its children as a prefab asset, whose copy it is from then on, and returns its GUID.</summary>
    /// <param name="variant">A variant of the prefab it is a copy of now, which it goes on following.</param>
    /// <exception cref="InvalidOperationException">It is the prefab that is open, or a variant is asked for and it is no copy.</exception>
    public Guid CreatePrefab(GameObject root, string relativePath, bool variant = false)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (InPrefab && root.Transform.Parent is null)
        {
            throw new InvalidOperationException("This is the prefab that is open. To make another one of it, use Duplicate or Create Variant in the Project panel.");
        }

        if (variant && root.Prefab.IsNone)
        {
            throw new InvalidOperationException($"'{root.Name}' is not a copy of a prefab, so there is nothing to make a variant of.");
        }

        Preview.PutBack();
        var prefab = Assets.WriteText(relativePath, PrefabLinks.NewPrefab(this, root, variant));
        PrefabLinks.LinkToNew(root, prefab);
        return prefab;
    }

    private void Replace(Scene scene, string? path)
    {
        Preview.PutBack();
        _below.Clear();
        _written.Clear();
        Enter(scene, path);
    }

    private void Enter(Scene scene, string? path)
    {
        scene.Prefabs = Prefabs;
        scene.TextAssets = Prefabs;
        AttachWorldServices(scene);
        Scene = scene;
        ScenePath = path;
        IsDirty = false;
        Selection.Clear();
        History.Reset();
        _savedSnapshot = path is null ? null : Serializer.Serialize(scene);
        SceneReplaced?.Invoke();
    }

    /// <summary>Puts <paramref name="json"/> in place of the edit scene, as one undo step; objects are found again by their ids.</summary>
    internal void Rewrite(string json, string label)
    {
        History.Commit();
        Restore(json);
        Edited(label);
    }

    /// <summary>After a <see cref="Rewrite"/> that came to the same scene: it is as saved or as changed as it was.</summary>
    internal void NothingChanged(string snapshot) => IsDirty = snapshot != _savedSnapshot;

    /// <summary>Undo/redo: rebuilds the scene from a snapshot; file and selection (by id) are kept.</summary>
    private void Restore(string snapshot)
    {
        var restored = Serializer.Deserialize(snapshot, ScenePath ?? Scene.Name).Scene;
        restored.Prefabs = Prefabs;
        restored.TextAssets = Prefabs;
        AttachWorldServices(restored);
        Scene = restored;
        IsDirty = snapshot != _savedSnapshot;
        Selection.Prune(restored);

        SceneReplaced?.Invoke();
    }

    private Scene CreateDefaultScene(string name)
    {
        var scene = new Scene(name);
        scene.CreateGameObject("Main Camera").AddComponent<Camera>();
        scene.Prefabs = Prefabs;
        scene.TextAssets = Prefabs;
        AttachWorldServices(scene);
        return scene;
    }
}
