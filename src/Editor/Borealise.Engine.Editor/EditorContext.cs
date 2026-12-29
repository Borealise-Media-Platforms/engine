// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Assets;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Core.Logging;
using Borealise.Engine.DebugUI.ImGuiBackend;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Graphics;
using Borealise.Engine.Platform;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Editor;

/// <summary>Services shared by the editor panels. Created in <see cref="EditorApp.Load"/> after the graphics device.</summary>
internal sealed partial class EditorContext
{
    public required IVulkanWindow Window { get; init; }

    public required IGraphicsDevice Device { get; init; }

    public required Renderer2D Renderer { get; init; }

    public required ResourceCache Resources { get; init; }

    public required SceneRenderer SceneRenderer { get; init; }

    public required ImGuiRenderer ImGui { get; init; }

    /// <summary>Draws the game UI of the play scene into the Game view.</summary>
    public required UI.UIRenderer GameUI { get; init; }

    public required EditorSession Session { get; init; }

    public required PlayModeController PlayMode { get; init; }

    public required InMemoryLoggerProvider Logs { get; init; }

    /// <summary>Diagnostics settings of this editor session: the project's, plus overrides made in the Diagnostics window (used from the next Play).</summary>
    public required Diagnostics.DiagnosticsSettings DiagnosticsSettings { get; set; }

    /// <summary>Per-logger levels and call-site capture (edited from the Console's Levels popup).</summary>
    public required LogHub LogHub { get; init; }

    public required ILogger Logger { get; init; }

    /// <summary>The user's editor preferences (Edit > Preferences), shared by every project.</summary>
    public EditorPreferences Preferences { get; } = EditorPreferences.Load(EditorPreferences.DefaultFile);

    /// <summary>The preferences were changed: whatever holds a copy takes it anew.</summary>
    public event Action? PreferencesChanged;

    public void TellPreferencesChanged() => PreferencesChanged?.Invoke();

    /// <summary>A file to open in the Script Editor whatever the preferences say (the Project panel's context menu).</summary>
    public string? OpenScriptInternallyRequest { get; set; }

    /// <summary>The last problem opening a file externally, shown by the Script Editor and the Project panel.</summary>
    public string? ExternalEditorError { get; set; }

    /// <summary>Opens a file in the external editor chosen in the preferences, at a line (1-based).</summary>
    public void OpenExternally(string file, int line = 1, int column = 1)
    {
        ExternalEditorError = ExternalEditor.Open(Preferences, file, line, column, Session.Project.RootDirectory);
        if (ExternalEditorError is { } error)
        {
            EditorLog.ExternalEditorFailed(Logger, file, error);
        }
    }

    /// <summary>The scene panels show and edit: the Play Mode copy while playing.</summary>
    public Scene ActiveScene => PlayMode.ActiveScene;

    public GameObject? Selected => Session.Selection.Resolve(ActiveScene);

    /// <summary>All selected objects; <see cref="Selected"/> is the last of them.</summary>
    public IReadOnlyList<GameObject> SelectedAll => Session.Selection.ResolveAll(ActiveScene);

    /// <summary>Breakpoints and stops of <c>.brlss</c> scripts in Play Mode.</summary>
    public ScriptDebugSession ScriptDebugger { get; } = new();

    /// <summary>Terrain world editing shared by the Inspector's terrain tools and the Scene view.</summary>
    public TerrainEditor TerrainEditor => field ??= new TerrainEditor(Logger);

    /// <summary>The terrain tools the Inspector shows under a WorldTerrain (set by <see cref="EditorApp"/>).</summary>
    public Panels.TerrainPanel? TerrainTools { get; set; }

    /// <summary>Objects hidden in the Scene view only (the Hierarchy's eye).</summary>
    public SceneVisibility Visibility { get; } = new();

    /// <summary>Scene audio: the edit scene's ambient sources, heard from the Scene view camera.</summary>
    public SceneAudioPreview AudioPreview => field ??= new SceneAudioPreview(PlayMode.Audio, clip => Session.Assets.ReadAllBytes(clip.Guid));

    /// <summary>Edit-mode preview of the selected object's particle systems.</summary>
    public ParticlePreview ParticlePreview { get; } = new();

    /// <summary>Tile brush shared by the inspector palette and the Scene view.</summary>
    public TilePainter Tiles { get; } = new();

    /// <summary>The selected tilemap while tile painting is on.</summary>
    public Tilemap? PaintedTilemap => Tiles.Active ? Selected?.GetComponent<Tilemap>() : null;

    /// <summary>Records an edit for undo. Edits made during Play Mode change only the copy and are discarded on Stop, but for what is marked to be kept (<see cref="KeptChanges"/>).</summary>
    /// <param name="edited">The type of component that was changed; null when it is another edit, or not known.</param>
    public void Changed(string label = "Edit", Type? edited = null)
    {
        _justGrouped = null;
        if (!PlayMode.IsPlaying)
        {
            Session.Edited(label);
            return;
        }

        try
        {
            PlayMode.Kept.Changed(SelectedAll, edited);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Serialization.SerializationException)
        {
            EditorLog.ActionFailed(Logger, ex, "Keep the change after Stop");
        }
    }

    private bool _editing;

    /// <summary>
    /// Runs a change made by an extension as one undo step; one inside another belongs to it. When it throws, the edit scene is put back as it was
    /// (a running game is left as it is) and the Console says why.
    /// </summary>
    /// <returns>Whether the change was made.</returns>
    public bool Edit(string label, Action change)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(change);
        if (_editing)
        {
            change();
            return true;
        }

        _editing = true;
        try
        {
            if (PlayMode.IsPlaying)
            {
                change();
            }
            else
            {
                Session.Try(label, change);
            }

            Changed(label);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            EditorLog.ActionFailed(Logger, ex, label);
            return false;
        }
        finally
        {
            _editing = false;
        }
    }

    public void Undo() => Step("Undo", () => Session.History.Undo());

    public void Redo() => Step("Redo", () => Session.History.Redo());

    /// <summary>A step may write files too (a prefab): one that cannot be written stops it, and the step is still there.</summary>
    private void Step(string action, Action step)
    {
        try
        {
            step();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            EditorLog.ActionFailed(Logger, ex, action);
        }
    }

    /// <summary>File to open in the Script Editor (full path); set by panels, handled by <see cref="EditorApp"/>.</summary>
    public string? OpenScriptRequest { get; set; }

    /// <summary>Set by panels; handled by <see cref="EditorApp"/> with an unsaved-changes check.</summary>
    public string? OpenSceneRequest { get; set; }

    /// <summary>A prefab to open by itself, over the scene; handled by <see cref="EditorApp"/>.</summary>
    public Guid? OpenPrefabRequest { get; set; }

    /// <summary>A content bundle to package (Project panel, prefab menu); the editor starts it when no build runs.</summary>
    public Borealise.Engine.Build.BundleRequest? BundleRequest { get; set; }

    /// <summary>Draws the project's extension sections for a component (<see cref="ExtensionHost.DrawInspectors"/>).</summary>
    public Action<Component>? ExtensionInspectors { get; set; }

    /// <summary>Whether an extension has a section for the component (<see cref="ExtensionHost.HasInspector"/>).</summary>
    public Func<Component, bool>? ExtensionHasInspector { get; set; }

    /// <summary>Draws the project's extension gizmos over the 2D Scene view (<see cref="ExtensionHost.DrawGizmos"/>).</summary>
    public Action<Extensions.ISceneGizmoDrawer>? ExtensionGizmos { get; set; }

    /// <summary>Dock node of the Game view (the central area); windows new to a saved layout dock there.</summary>
    public uint CenterDockId { get; set; }

    /// <summary>A UI layout (full path) to open in the UI Editor this frame.</summary>
    public string? OpenUILayoutRequest { get; set; }

    /// <summary>A terrain world (<c>.brlsterrain</c>) to edit next frame, through the WorldTerrain that uses it in the open scene.</summary>
    public Guid? OpenTerrainRequest { get; set; }

    /// <summary>A conversation (a text file's asset) to open in the Conversations window next frame.</summary>
    public Guid? OpenConversationRequest { get; set; }

    /// <summary>An animator controller (<c>.brlsanimator</c>) to open in the Animator window next frame.</summary>
    public string? OpenAnimatorRequest { get; set; }

    /// <summary>A tile set (<c>.brlstiles</c>, full path) to open in the Tile Set editor next frame.</summary>
    public string? OpenTileSetRequest { get; set; }

    /// <summary>A sprite animation (<c>.brlsanim</c>, full path) to open in the Sprite Animation editor next frame.</summary>
    public string? OpenSpriteAnimationRequest { get; set; }

    /// <summary>A picture (full path) to open in the Sprite Cutter next frame, and the cut to choose there (<c>sprite/...</c>).</summary>
    public (string File, string? Cut)? OpenSpriteCutsRequest { get; set; }

    /// <summary>A file or folder was renamed or moved in the Project panel (full paths, old and new); open tabs follow it.</summary>
    public event Action<string, string>? FileMoved;

    /// <summary>Tells the open scene, the project and the tabs that something in Assets is elsewhere now (paths relative to it).</summary>
    public void AssetMoved(string from, string to)
    {
        Session.FileMoved(from, to);
        var assets = Session.Assets.AssetsDirectory;
        ScriptMoved(AssetPaths.Resolve(assets, from), AssetPaths.Resolve(assets, to));
    }

    /// <summary>The same for a file outside Assets, which only tabs can have open.</summary>
    public void ScriptMoved(string from, string to) => FileMoved?.Invoke(from, to);

    public GameObject CreateGameObject(string name, Transform? parent = null)
    {
        var gameObject = ActiveScene.CreateGameObject(name, parent);
        Session.Selection.Select(gameObject);
        Changed("Create");
        return gameObject;
    }

    /// <summary>Instantiates a prefab asset into the active scene and selects it. Failures are logged.</summary>
    public GameObject? InstantiatePrefab(Guid prefab, Transform? parent, Mathematics.Vector2? position = null)
    {
        try
        {
            var instance = ActiveScene.Instantiate(new AssetRef(prefab), parent);
            if (position is { } p)
            {
                instance.Transform.Position = p;
            }

            PrefabLinks.Link(Session, instance, prefab);
            Session.Selection.Select(instance);
            Changed("Instantiate Prefab");
            return instance;
        }
        catch (InvalidOperationException ex)
        {
            EditorLog.ActionFailed(Logger, ex, "Instantiate prefab");
            return null;
        }
    }

    /// <summary>Saves a prefab's copy to the prefab and updates the others (<see cref="PrefabLinks.Apply"/>).</summary>
    public void ApplyPrefab(GameObject copy) => WithPrefab("Apply prefab", () =>
    {
        var outside = PrefabLinks.PointsOutside(Session, copy);
        var (copies, files) = PrefabLinks.Apply(Session, copy);
        EditorLog.PrefabApplied(Logger, copy.Name, copies, files);
        if (outside.Count > 0)
        {
            EditorLog.PrefabLeftOutside(Logger, copy.Name, string.Join(", ", outside));
        }
    });

    public void RevertPrefab(GameObject copy) => WithPrefab("Revert to prefab", () => PrefabLinks.Revert(Session, copy));

    /// <summary>Saves one change of a copy to the prefab (<see cref="PrefabLinks.Apply(EditorSession, GameObject, PrefabChange)"/>).</summary>
    public void ApplyPrefab(GameObject copy, PrefabChange change) => WithPrefab("Apply to prefab", () =>
    {
        var (copies, files) = PrefabLinks.Apply(Session, copy, change);
        EditorLog.PrefabApplied(Logger, copy.Name, copies, files);
    });

    public void RevertPrefab(IReadOnlyList<(Guid Copy, PrefabChange Change)> changes) => WithPrefab("Revert to prefab", () => PrefabLinks.Revert(Session, changes));

    private void WithPrefab(string action, Action run)
    {
        if (PlayMode.IsPlaying)
        {
            EditorLog.Warning(Logger, $"{action}: stop the game first.");
            return;
        }

        try
        {
            run();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or Serialization.SerializationException or Newtonsoft.Json.JsonException)
        {
            EditorLog.ActionFailed(Logger, ex, action);
        }
    }

    /// <summary>
    /// Instantiates an imported model (FBX, glTF, GLB) into the active scene as a GameObject hierarchy whose mesh
    /// renderers reference the model's meshes, and selects its root. A model that has not imported is logged.
    /// </summary>
    public GameObject? InstantiateModel(Guid model, Transform? parent, Mathematics.Vector3? position = null)
    {
        var path = Session.Assets.Get(model)?.Path ?? model.ToString();
        if (Session.Assets.ReadArtifact(model, Assets.Models.ModelArtifact.Name) is not { } artifact)
        {
            EditorLog.Warning(Logger, $"Model '{path}' has not imported; fix its import errors (see the asset inspector) and try again.");
            return null;
        }

        Assets.Models.ModelData data;
        try
        {
            data = Assets.Models.ModelArtifact.Read(artifact, name => Session.Assets.ReadArtifact(model, name));
        }
        catch (InvalidDataException ex)
        {
            EditorLog.ActionFailed(Logger, ex, "Instantiate model");
            return null;
        }

        var instance = Runtime.ModelInstantiation.Instantiate(ActiveScene, model, data, Path.GetFileNameWithoutExtension(path), parent);
        if (position is { } p)
        {
            instance.Transform.Position = p;
        }

        Session.Selection.Select(instance);
        Changed("Instantiate Model");
        return instance;
    }

    /// <summary>Resolves a dragged asset path to its GUID and type.</summary>
    public (Guid Guid, string Type)? ResolveAsset(string relativePath) =>
        Session.Assets.TryGetGuid(relativePath, out var guid) && Session.Assets.GetAssetType(guid) is { } type ? (guid, type) : null;

    private IReadOnlyList<string> _copied = []; // the objects of the last copy, as prefabs' texts

    public bool CanPaste => _copied.Count > 0;

    public void Copy(IReadOnlyList<GameObject> gameObjects)
    {
        Session.Preview.PutBack();
        _copied = [.. GroupDrag.TopLevel(gameObjects).Select(Session.Serializer.SerializePrefab)];
    }

    /// <summary>Puts what was copied beside the selected object and selects it.</summary>
    public void Paste()
    {
        if (CanPaste)
        {
            var beside = Selected;
            PutCopies([.. _copied.Select(c => (c, beside))], "Paste");
        }
    }

    /// <summary>Puts a copy beside each of them and selects the copies.</summary>
    public void Duplicate(IReadOnlyList<GameObject> gameObjects) =>
        PutCopies([.. GroupDrag.TopLevel(gameObjects).Select(o => (Session.Serializer.SerializePrefab(o), (GameObject?)o))], "Duplicate");

    private void PutCopies(IReadOnlyList<(string Copied, GameObject? Beside)> copies, string action)
    {
        try
        {
            Session.Selection.Select([.. copies.Select(c => ObjectCopies.Paste(Session, ActiveScene, c.Copied, c.Beside))]);
            Changed(action);
        }
        catch (Serialization.SerializationException ex)
        {
            EditorLog.ActionFailed(Logger, ex, action);
        }
    }

    public void Delete(GameObject gameObject) => Delete([gameObject]);

    public void Delete(IReadOnlyList<GameObject> gameObjects)
    {
        if (PlayMode.IsPlaying)
        {
            foreach (var gameObject in gameObjects)
            {
                gameObject.Destroy(); // deferred to the end of the play frame
            }

            return;
        }

        SceneEditing.Delete(Session, gameObjects);
    }
}

/// <summary>A render target that follows the size of the panel showing it, under a stable ImGui texture id.</summary>
internal sealed class ViewTarget : IDisposable
{
    private readonly EditorContext _context;
    private readonly string _name;
    private int _requestedWidth = 1;
    private int _requestedHeight = 1;
    private bool _smooth, _requestedSmooth;

    public ViewTarget(EditorContext context, string name)
    {
        _context = context;
        _name = name;
        Target = context.Device.CreateRenderTarget(1, 1, SamplerState.PointClamp, name, depth: true);
        Id = context.ImGui.Register(Target);
    }

    public RenderTarget2D Target { get; private set; }

    public nint Id { get; }

    /// <param name="smooth">It is shown smaller or larger than it is.</param>
    public void Request(int width, int height, bool smooth = false)
    {
        _requestedSmooth = smooth;
        _requestedWidth = Math.Max(1, width);
        _requestedHeight = Math.Max(1, height);
    }

    /// <summary>Recreates the target if the panel changed size. Call during rendering, before drawing into it.</summary>
    public void EnsureSize()
    {
        if (Target.Width == _requestedWidth && Target.Height == _requestedHeight && _smooth == _requestedSmooth)
        {
            return;
        }

        var old = Target;
        Target = _context.Device.CreateRenderTarget(_requestedWidth, _requestedHeight, _requestedSmooth ? SamplerState.LinearClamp : SamplerState.PointClamp, _name, depth: true); // 3D views depth-test
        _smooth = _requestedSmooth;
        _context.ImGui.Rebind(Id, Target);
        old.Dispose();
    }

    public void Dispose()
    {
        _context.ImGui.Unregister(Target);
        Target.Dispose();
    }
}
