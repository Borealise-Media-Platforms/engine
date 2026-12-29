// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using ImGuiNET;
using Borealise.Engine.Core.Logging;
using Borealise.Engine.DebugUI.ImGuiBackend;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor;

/// <summary>What the shell shows of the editor: refreshed from <see cref="EditorApp.ShellState"/> a few times a second.</summary>
internal sealed record ShellState(
    string SceneName,
    bool Dirty,
    bool Playing,
    bool Paused,
    double PlayTime,
    string? UndoLabel,
    string? RedoLabel,
    bool Is3D,
    bool Hand,
    GizmoTool Tool,
    bool PivotCenter,
    bool LocalSpace,
    bool Snap,
    string Scripts,
    ScriptState ScriptState,
    string? Build,
    LogEntry? LastLog,
    int Kept);

/// <summary>
/// The editor's side of the Avalonia shell: its menus, its state and the commands the shell's toolbar gives. The shell
/// calls these on the thread that runs the frames; commands wait for the start of the next frame
/// (<see cref="RunShellCommands"/>), inside it as the ImGui ones run, since some open ImGui dialogs.
/// </summary>
internal sealed partial class EditorApp
{
    private readonly Queue<Action> _shellCommands = new();
    private LogEntry? _lastLog;

    /// <summary>The shell draws the menus and the toolbar: the ImGui workspace leaves them out.</summary>
    public bool Hosted { get; set; }

    /// <summary>
    /// The ImGui windows the shell shows as its own panels (set before the editor loads): the editor does not draw them,
    /// and its layouts leave room only for the rest.
    /// </summary>
    public HashSet<string> ShellOwned { get; } = new(StringComparer.Ordinal);

    /// <summary>The shell's Script Editor: scripts open there instead of in the ImGui one.</summary>
    internal Action<string>? ShellOpenScript { get; set; }

    /// <summary>Gives the keyboard to the engine's view: after a click in a palette its keys are for the scene.</summary>
    internal Action? ShellFocusScene { get; set; }

    /// <summary>Brings the Scene tab to the front.</summary>
    internal Action? ShellShowScene { get; set; }

    internal ScriptReloadController ShellScripts => _scripts;

    private void OpenScriptInEditor(string path)
    {
        if (ShellOpenScript is { } open)
        {
            open(path);
        }
        else
        {
            _scriptEditor.Open(path);
        }
    }

    /// <summary>What the engine's surface shows under the shell: the ImGui workspace, or the game filling it.</summary>
    internal ShellSurface ShellSurfaceView { get; set; }

    /// <summary>The engine's surface has keyboard focus (the game takes input only then).</summary>
    internal bool ShellEngineFocused { get; set; }

    /// <summary>Play was pressed: the shell's Game tab comes forward (true once).</summary>
    internal bool ShellTakeGameFocus() => _gameView.TakeFocusRequest();

    /// <summary>Under the shell's Game tab ImGui is not drawn, so its invisible windows must not take the mouse.</summary>
    private void KeepInputFromHiddenImGui()
    {
        if (ShellSurfaceView != ShellSurface.Workspace)
        {
            var io = ImGui.GetIO();
            io.AddMousePosEvent(-float.MaxValue, -float.MaxValue);
            for (var button = 0; button < 3; button++)
            {
                io.AddMouseButtonEvent(button, false);
            }

            io.AddFocusEvent(false);
        }
    }

    /// <summary>ImGui is told of no buttons under the shell's tabs, so a drag there is asked of the window: it is one undo step.</summary>
    private bool ShellDragging => Borealise.Engine.Editor.Shell.Properties.PropertyRow.Scrubbing || (ShellSurfaceView != ShellSurface.Workspace && _context.Window.Input.IsMouseButtonDown(MouseButton.Left));

    /// <summary>Under the shell's Scene tab the view fills the surface; elsewhere the ImGui window, unless the shell owns it.</summary>
    private void DrawSceneView()
    {
        if (ShellSurfaceView == ShellSurface.Scene)
        {
            _sceneView.DrawDirect(_context.Window.FramebufferWidth, _context.Window.FramebufferHeight, ShellEngineFocused);
        }
        else if (ShellOwned.Contains("Scene"))
        {
            _sceneView.Hide();
        }
        else
        {
            _sceneView.Draw();
        }
    }

    internal Panels.SceneViewPanel ShellSceneView => _sceneView;

    private void DrawGameView()
    {
        if (ShellSurfaceView == ShellSurface.Game)
        {
            _gameView.DrawDirect(_context.Window.FramebufferWidth, _context.Window.FramebufferHeight, ShellEngineFocused);
        }
        else if (Hosted)
        {
            _gameView.Hide();
        }
        else
        {
            _gameView.Draw();
        }
    }

    /// <summary>The shell's Scene or Game tab: its view drawn over the back buffer, the game's where its screen is.</summary>
    private void PresentView(RenderTarget2D target, Rect? place = null)
    {
        var (width, height) = (_context.Window.FramebufferWidth, _context.Window.FramebufferHeight);
        var camera = new Camera2D(width, height);
        camera.UsePixelUnits();
        camera.Position = new Vector2(width * 0.5f, height * 0.5f);
        var (at, size) = place is { } p ? (p.Position, p.Size) : (Vector2.Zero, new Vector2(width, height));
        _context.Renderer.Begin(camera).Draw(target, at, size, Color.White, pivot: Vector2.Zero);
        _context.Renderer.End();
    }

    /// <summary>Draws an ImGui window unless the shell shows it as its own panel.</summary>
    private void DrawUnlessOwned(string window, Action draw)
    {
        if (!ShellOwned.Contains(window))
        {
            draw();
        }
    }

    /// <summary>
    /// An asset dragged from a shell panel (its path in Assets), offered to the ImGui panels as an external drag source,
    /// so the Scene view and the tool panels take it as from the ImGui Project panel. The shell sends the mouse
    /// button with it; <see cref="ShellDragEnding"/> after the release keeps it one more frame, for the drop.
    /// </summary>
    internal string? ShellDragAsset { get; set; }

    internal bool ShellDragEnding { get; set; }

    /// <summary>What is dragged along with <see cref="ShellDragAsset"/>, when several files are: the Scene view takes them all.</summary>
    internal IReadOnlyList<string> ShellDragMore { get; set; } = [];

    /// <summary>Shows an asset in the Project panel, without selecting it: Properties stay on the object.</summary>
    internal Action<Guid>? ShellReveal { get; set; }

    private Shell.Assets.Thumbnails? _thumbnails;

    /// <summary>The small pictures of files, one store for every place that shows them.</summary>
    internal Shell.Assets.Thumbnails ShellThumbnails => _thumbnails ??= new Shell.Assets.Thumbnails(this);

    /// <summary>Looks for new and changed files in the next frame instead of in two seconds.</summary>
    internal void ShellRefreshAssets() => Shell(() => _lastAssetRefresh = double.NegativeInfinity);

    private readonly Dictionary<Guid, (string Settings, IReadOnlyList<Assets.SpriteCut> Cuts)> _cuts = [];

    /// <summary>The pictures cut out of a texture; none of another file.</summary>
    internal IReadOnlyList<Assets.SpriteCut> ShellCuts(Assets.AssetRecord record)
    {
        if (record.Type != Serialization.AssetTypes.Texture)
        {
            return [];
        }

        if (!_cuts.TryGetValue(record.Guid, out var known) || known.Settings != record.SettingsHash)
        {
            _cuts[record.Guid] = known = (record.SettingsHash, _context.Session.Assets.GetTextureSettings(record.Guid).Sprites); // asked for with every frame
        }

        return known.Cuts;
    }

    /// <summary>The cut a reference names; null when it names none, or one that is gone.</summary>
    internal Assets.SpriteCut? ShellCut(AssetRef asset) =>
        asset.SubAsset is { } part && _context.Session.Assets.Get(asset.Guid) is { } record ? ShellCuts(record).FirstOrDefault(c => c.SubAsset == part) : null;

    /// <summary>How the part of an asset is called that a reference names; null when it names none.</summary>
    internal string? ShellPartName(AssetRef asset) => asset.SubAsset is not { } part ? null
        : !part.StartsWith(Assets.SpriteCut.SubAssetPrefix, StringComparison.Ordinal) ? part.Replace(Runtime.ModelCache.MeshSubAssetPrefix, "", StringComparison.Ordinal)
        : ShellCut(asset)?.Name ?? "a cut that is gone";

    /// <summary>The meshes of a model, by name.</summary>
    internal IReadOnlyList<string> ShellMeshes(Assets.AssetRecord model) => _inspector.ModelMeshNames(model);

    /// <summary>The project file was saved from Project Settings: a profile chosen for the build may be gone.</summary>
    internal void ShellProjectSaved()
    {
        var profiles = project.EffectiveBuildProfiles;
        if (profiles.All(p => p.Name != _build.Profile))
        {
            _build.Profile = (profiles.FirstOrDefault(p => p.Name == "release") ?? profiles[0]).Name;
        }

        _context.Session.Scene.SortingLayers = _context.ActiveScene.SortingLayers = project.Sorting.ToLayers();
        ShellProjectChanged?.Invoke();
    }

    /// <summary>Project Settings were saved.</summary>
    internal event Action? ShellProjectChanged;

    private void SubmitShellDrag()
    {
        if (ShellDragAsset is { } path && ImGui.BeginDragDropSource(ImGuiDragDropFlags.SourceExtern))
        {
            Gui.SetStringPayload(Gui.AssetPayload, path);
            ImGui.TextUnformatted(path);
            ImGui.EndDragDropSource();
        }
    }

    private void EndShellDrag()
    {
        if (ShellDragEnding)
        {
            if (ShellSurfaceView == ShellSurface.Scene && ShellDragAsset is { } path)
            {
                var right = 0f;
                foreach (var one in ShellDragMore.Prepend(path)) // no ImGui drop target under the shell's Scene tab
                {
                    right += _sceneView.Drop(one, _context.Window.Input.MousePosition, right); // pictures stand next to each other
                }
            }

            (ShellDragAsset, ShellDragMore, ShellDragEnding) = (null, [], false);
        }
    }

    /// <summary>The shell's tools for the Window menu, those with a tab ticked.</summary>
    internal Func<IReadOnlyList<MenuEntry>>? ShellTools { get; set; }

    /// <summary>Gives the shell's panels their usual sizes and brings its first tabs forward.</summary>
    internal Action? ShellResetLayout { get; set; }

    /// <summary>Shows a window of the shell by name (About, Preferences...); false when the shell has none, or there is no shell.</summary>
    internal Func<string, bool>? ShellWindows { get; set; }

    /// <summary>The folder the Project panel shows, within Assets: where a tool puts a new file.</summary>
    internal Func<string>? ShellProjectFolder { get; set; }

    /// <summary>Opens a file as a double click in Project does.</summary>
    internal Action<Shell.Assets.ProjectEntry>? ShellOpenFile { get; set; }

    /// <summary>The panels beside and below the view.</summary>
    internal Func<IReadOnlyList<(string Title, string Icon, Action Open)>>? ShellPanels { get; set; }

    /// <summary>The full name of the component Help is to show.</summary>
    internal string? ShellHelpAbout { get; private set; }

    /// <summary>Opens the help about a component; null: about the selected object's.</summary>
    internal void ShellHelp(Type? component = null)
    {
        ShellHelpAbout = (component ?? ShellSelected?.Components.FirstOrDefault(c => c is not Transform and not Borealise.Engine.Scenes.MissingComponent)?.GetType())?.FullName;
        ShellWindows?.Invoke("Help");
    }

    /// <summary>Adds a component to the selected objects that have none of its type.</summary>
    internal void ShellAdd(Type component) => ShellEdit("Add Component", () =>
    {
        foreach (var one in _context.SelectedAll.Where(o => o.Components.All(c => c.GetType() != component)))
        {
            one.AddComponent(component);
        }
    });

    /// <summary>The build of the shell's Build Settings: profile, options, state.</summary>
    internal BuildController ShellBuild => _build;

    internal IReadOnlyList<Runtime.BuildProfile> ShellBuildProfiles => project.EffectiveBuildProfiles;

    /// <summary>Builds (and runs) after asking to save the scene, as the menu does.</summary>
    internal void ShellStartBuild(bool run) => StartBuild(run);

    /// <summary>Makes the ZIP for a game site after asking about unsaved files, as the menu does.</summary>
    internal void ShellPublishForTheBrowser() => PublishForTheBrowser();

    internal void ShellPublishForAndroid() => PublishForAndroid();

    internal void ShellRunOnPhone(bool remove) => RunOnPhone(remove);

    /// <summary>A package import for the shell's Import Package window, which disposes it when closed.</summary>
    internal PackageImportSession ShellPackageSession() => new(_context, _scripts);

    /// <summary>The project's scenes by their path in Assets, for the shell's Open Scene.</summary>
    internal IReadOnlyList<string> ShellScenes() => Directory.Exists(project.AssetsDirectory) ? [.. Directory.EnumerateFiles(project.AssetsDirectory, "*.brls", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(project.AssetsDirectory, f).Replace('\\', '/')).Order(StringComparer.OrdinalIgnoreCase)] : [];

    /// <summary>Opens a scene at the start of the next frame, after asking about unsaved changes.</summary>
    internal void ShellOpenScene(string scene) => _context.OpenSceneRequest = scene;

    internal string ShellSceneName => _context.Session.ScenePath ?? $"Scenes/{_context.Session.Scene.Name}.brls";

    internal string ShellSceneTitle => _context.Session.DisplayName.TrimEnd('*');

    internal bool ShellSaveSceneAs(string path) => Save(path);

    /// <summary>What waited for the scene to be saved when Save turned out to need a name; it runs after that.</summary>
    internal Action? ShellTakeAfterSave()
    {
        var after = _afterSave;
        _afterSave = null;
        return after;
    }

    private Action? _afterSave;

    /// <summary>The answer to the question about unsaved changes: what was asked for goes on.</summary>
    internal void ShellFinishPending(bool save)
    {
        if (!save)
        {
            RunPending();
            return;
        }

        (_afterSave, var pending) = (RunPending, _afterUnsavedPrompt);
        if (Save())
        {
            _afterSave = null;
            _afterUnsavedPrompt = pending;
            RunPending();
        }
    }

    internal void ShellValidateBuild() => GuardUnsaved(_build.StartValidation);

    internal void ShellOpenFolder(string folder)
    {
        if (Directory.Exists(folder))
        {
            OpenFolder(folder);
        }
    }

    /// <summary>Shows a file or a folder in the system's file manager; when that fails the Console says why.</summary>
    internal void ShellShowInFiles(string path) => OpenFolder(path);

    /// <summary>Opens <paramref name="name"/> in the shell when it has that window, else the ImGui one.</summary>
    private void OpenWindow(string name, Action imGui)
    {
        if (ShellWindows?.Invoke(name) != true)
        {
            imGui();
        }
    }

    /// <summary>The panel to bring to the front on start (<c>--focus</c>), for the shell's docks too.</summary>
    internal string? ShellFocus => options.FocusWindow;

    /// <summary>The editor's frame profiler, for the shell's Profiler.</summary>
    internal Core.Diagnostics.FrameProfiler ShellProfiler => _profiler;

    /// <summary>The editor's state, for the shell's panels; they read it on the thread that runs the frames.</summary>
    internal EditorContext ShellContext => _context;

    /// <summary>The UI layout editor whose document and preview the shell's UI Editor tab shows.</summary>
    internal Panels.UIEditorPanel ShellUIEditor => _uiEditor;

    /// <summary>The asset editors whose documents and previews the shell's Properties show.</summary>
    internal Panels.AssetInspector ShellAssetEditors => _inspector.AssetEditors;

    /// <summary>The project's editor extensions, whose windows and inspectors the shell draws.</summary>
    internal ExtensionHost ShellExtensions => _extensions;

    /// <summary>The top-level menus, each built when it opens.</summary>
    public IReadOnlyList<TopMenu> ShellMenus => Menus();

    public ShellState? ShellState => _context is null ? null : new(
        _context.Session.DisplayName,
        _context.Session.IsDirty,
        _context.PlayMode.IsPlaying,
        _context.PlayMode.State == PlayState.Paused,
        _context.PlayMode.IsPlaying ? _context.PlayMode.Time.TotalTime : 0d,
        _context.Session.History.CanUndo ? _context.Session.History.UndoLabel ?? "" : null,
        _context.Session.History.CanRedo ? _context.Session.History.RedoLabel ?? "" : null,
        _sceneView.Is3D,
        _sceneView.Hand,
        _sceneView.Tool,
        _sceneView.PivotCenter,
        _sceneView.LocalSpace,
        _sceneView.AlwaysSnap,
        _scripts.StatusText,
        _scripts.State,
        _build.Status,
        Volatile.Read(ref _lastLog),
        _context.PlayMode.IsPlaying ? _context.PlayMode.Kept.Count : 0);

    /// <summary>Runs <paramref name="command"/> at the start of the next frame.</summary>
    public void Shell(Action command) => _shellCommands.Enqueue(command);

    public void ShellTogglePlay() => Shell(TogglePlay);

    public void ShellStartOver() => Shell(StartOver);

    public void ShellTogglePause() => Shell(() => _context.PlayMode.TogglePause());

    public void ShellStep() => Shell(() => _context.PlayMode.Step());

    public void ShellSave() => Shell(() => Save());

    public void ShellUndo() => Shell(() => _context.Undo());

    public void ShellRedo() => Shell(() => _context.Redo());

    /// <summary>A file was saved in the Script Editor: it compiles now, not when the disk is looked at next.</summary>
    internal void ShellScriptSaved() => Shell(_scripts.Saved);

    public void ShellRecompile() => Shell(() => _scripts.Rebuild());

    public void ShellHand() => Shell(() => _sceneView.Hand = true);

    public void ShellTool(GizmoTool tool) => Shell(() => _sceneView.Tool = tool);

    public void ShellTogglePivot() => Shell(() => _sceneView.PivotCenter = !_sceneView.PivotCenter);

    public void ShellToggleLocal() => Shell(() => _sceneView.LocalSpace = !_sceneView.LocalSpace);

    public void ShellToggleSnap() => Shell(() => _sceneView.AlwaysSnap = !_sceneView.AlwaysSnap);

    /// <summary>The object the shell's Properties show: the selection, in the scene being edited or played.</summary>
    public GameObject? ShellSelected => _context?.Session.Selection.Asset is null ? _context?.Selected : null;

    /// <summary>The asset the shell's Properties show, when an asset (not an object) is selected.</summary>
    public Guid? ShellSelectedAsset => _context?.Session.Selection.Asset;

    /// <summary>The component types that can be added, by id (Transform is every object's own).</summary>
    public IEnumerable<KeyValuePair<string, Type>> ShellComponentTypes =>
        _context.Session.Registry.Types.Where(t => t.Value != typeof(Transform)).OrderBy(t => t.Key, StringComparer.Ordinal);

    /// <summary>Applies an edit at the start of the next frame and records it for undo under <paramref name="label"/>.</summary>
    /// <param name="edited">The type of component it changes, when it is one.</param>
    public void ShellEdit(string label, Action apply, Type? edited = null) => Shell(() =>
    {
        apply();
        _context.Changed(label, edited);
    });

    /// <summary>
    /// A change of the scene that belongs with one of the layout (a button's action and what it does): one step for both, whichever of them
    /// goes back. Saving the layout then saves the scene too (<see cref="ShellSaveLinks"/>).
    /// </summary>
    /// <param name="from">The layout's <see cref="UILayoutDocument.Steps"/> before its part of the change.</param>
    internal void ShellEditWith(UILayoutDocument layout, int from, string label, Action apply) => Shell(() =>
    {
        _linksToSave |= UIWiring.StepOfBoth(_context.Session, layout, from, label, apply);
    });

    private bool _linksToSave;

    /// <summary>The layout is saved: the scene as well when it has new links of it, or the buttons would do nothing after the next start.</summary>
    internal void ShellSaveLinks() => Shell(() =>
    {
        if (_linksToSave && _context.Session.IsDirty && !_context.PlayMode.IsPlaying)
        {
            Save();
        }

        _linksToSave = false;
    });

    /// <summary>Sets a member as the Inspector does: through its checks (a rejected value is logged, not applied).</summary>
    /// <remarks>
    /// The same change goes to this component of every selected object, which keeps the rest of its value (<see cref="MemberChanges"/>): its
    /// own Y when X was set. A list goes to those whose list was the same.
    /// </remarks>
    /// <param name="touched">The part of the value that was given; empty for the whole.</param>
    public void ShellSetMember(Component component, InspectableMember member, object? value, string touched = "") => Shell(() =>
    {
        if (component.IsDestroyed)
        {
            return;
        }

        var before = member.GetValue(component);
        foreach (var one in ShellSame(component))
        {
            var its = value;
            if (one != component && !MemberChanges.For(member, before, value, member.GetValue(one), touched, out its))
            {
                continue;
            }

            if (member.TrySetValue(one, its, out var error))
            {
                _context.Changed("Edit Property", component.GetType());
            }
            else
            {
                EditorLog.Warning(_logger, $"Edit rejected: {error}");
                return;
            }
        }
    });

    /// <summary>The component and its like on the other selected objects: the first of its type each has.</summary>
    internal IReadOnlyList<Component> ShellSame(Component component) =>
        _context.SelectedAll is { Count: > 1 } all && all.Contains(component.GameObject)
            ? [component, .. all.Where(o => o != component.GameObject).Select(o => o.Components.FirstOrDefault(c => c.GetType() == component.GetType())).OfType<Component>()]
            : [component];

    /// <summary>The scene being edited, or its Play Mode copy.</summary>
    public Scene? ShellScene => _context?.ActiveScene;

    /// <summary>Hidden, locked and pinned objects (the Structure tree's columns).</summary>
    public SceneVisibility? ShellVisibility => _context?.Visibility;

    public Guid? ShellSelectedId => _context?.Session.Selection.Id;

    /// <summary>
    /// Whether the window runs the menu's shortcuts also while the keyboard is in the engine's view. It hears every key press by
    /// itself; the engine looks once a frame, and on a slow computer a quick Ctrl+D came and went between two frames. The
    /// playing game keeps its keys, and the terrain tools have an undo, a copy and a paste of their own.
    /// </summary>
    public bool ShellTakesShortcuts => _context is { } context && context.TerrainEditor.Target is null && !context.PlayMode.IsPlaying;

    /// <summary>Every selected object; <see cref="ShellSelected"/> is the last of them.</summary>
    public IReadOnlyList<GameObject> ShellSelectedAll => _context?.SelectedAll ?? [];

    public bool ShellIsSelected(Guid id) => _context?.Session.Selection.Ids.Contains(id) == true;

    /// <summary>Ctrl+click on an object.</summary>
    public void ShellToggleSelected(GameObject gameObject) => Shell(() => _context.Session.Selection.Toggle(gameObject));

    /// <summary>Selects exactly these; Properties show the last.</summary>
    public void ShellSelectAll(IReadOnlyList<GameObject> gameObjects) => Shell(() => _context.Session.Selection.Select(gameObjects));

    public void ShellSelect(GameObject gameObject) => Shell(() => _context.Session.Selection.Select(gameObject));

    /// <summary>
    /// What a reference to an object can point at: None, then the active scene's objects, or their component of the member's type.
    /// </summary>
    public IReadOnlyList<(string Name, object? Value)> ShellReferenceChoices(InspectableMember member)
    {
        List<(string Name, object? Value)> choices = [("None", null)];
        foreach (var gameObject in _context.ActiveScene.GameObjects)
        {
            if (MemberInspector.ResolveReference(member, gameObject) is { } value)
            {
                choices.Add((gameObject.Name, value));
            }
        }

        return choices;
    }

    /// <summary>How a reference shows: the object's name (and component), the asset's path, or None / Missing.</summary>
    public string ShellDescribe(object? value) => value switch
    {
        GameObject g => g.Name,
        Component c => $"{c.GameObject.Name} ({c.GetType().Name})",
        AssetRef { IsNone: true } => "None",
        AssetRef r => (_context.Session.Assets.Get(r.Guid)?.Path ?? $"Missing ({r.Guid})") + (ShellPartName(r) is { } part ? $" / {part}" : ""),
        _ => "None",
    };

    /// <summary>Turns a component on or off in one undo step.</summary>
    public void ShellEnable(Component component, bool enabled) => ShellEdit("Toggle Component", () =>
    {
        foreach (var one in ShellSame(component))
        {
            one.Enabled = enabled;
        }
    }, component.GetType());

    /// <summary>The Hierarchy's Create entries, for a new child of <paramref name="parent"/> (null: at the root).</summary>
    public IReadOnlyList<MenuEntry> ShellCreateEntries(GameObject? parent) => _hierarchy.CreateEntries(parent?.Transform);

    /// <summary>The Structure's entries for a row: what <see cref="ShellObjectEntries"/> has, pasting beside it.</summary>
    internal IReadOnlyList<MenuEntry> ShellRowEntries(GameObject gameObject) => ShellObjectEntries(ShellActOn(gameObject), new MenuEntry("Paste beside", "Ctrl+V", () =>
    {
        _context.Session.Selection.Select(gameObject);
        _context.Paste();
    }, _context.CanPaste));

    /// <summary>Puts the keyboard in the selected object's name (the shell's Properties).</summary>
    internal Action? ShellRename { get; set; }

    /// <summary>Deletes <paramref name="gameObject"/> as the Hierarchy does (one undo step; in Play Mode only the copy).</summary>
    public void ShellDelete(GameObject gameObject) => Shell(() => _context.Delete(ShellActOn(gameObject)));

    /// <summary>What a menu on an object is about: the whole selection if it is part of it, else the object alone.</summary>
    internal IReadOnlyList<GameObject> ShellActOn(GameObject gameObject) =>
        _context.SelectedAll is { Count: > 1 } all && all.Contains(gameObject) ? all : [gameObject];

    public void ShellToggleHidden(GameObject gameObject) => Shell(() => _context.Visibility.Toggle(gameObject));

    public void ShellToggleLocked(GameObject gameObject) => Shell(() => _context.Visibility.ToggleLock(gameObject));

    public void ShellTogglePinned(GameObject gameObject) => Shell(() => _context.Visibility.TogglePin(gameObject));

    /// <summary>The 3D handles: the transform bar shows and sets their snap steps.</summary>
    public TransformGizmo3D ShellGizmo => _sceneView.Gizmo3D;

    /// <summary>Keeps the newest warning or error (from any thread) for the shell's status bar.</summary>
    private void TrackLastLog() => logs.EntryAdded += entry =>
    {
        if (entry.Level >= Microsoft.Extensions.Logging.LogLevel.Information)
        {
            Volatile.Write(ref _lastLog, entry);
        }
    };

    private void RunShellCommands()
    {
        while (_shellCommands.TryDequeue(out var command))
        {
            command();
        }
    }
}
