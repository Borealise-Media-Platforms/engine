// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Microsoft.Extensions.Logging;
using Borealise.Engine.Core.Timing;
using Borealise.Engine.Scripting.Missions;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Services;

/// <summary>The running game saved for a C# code reload: scene JSON written with the old types, plus mission states.</summary>
public sealed record PlaySnapshot(string Json, string Name, IReadOnlyDictionary<Guid, MissionSaveData> Missions);

public enum PlayState
{
    Editing,
    Playing,
    Paused,
}

/// <summary>
/// Runs a copy of the edit scene. The copy is made by saving and re-loading through the scene serializer,
/// so it is exactly what a standalone build would load, shares no objects with the edit scene, and keeps
/// object ids (selection carries over). Stop discards the copy; the edit scene is never touched.
/// </summary>
public sealed partial class PlayModeController(EditorSession session, ILoggerFactory loggerFactory) : ISceneLoader
{
    private readonly ILogger _logger = loggerFactory.CreateLogger("PlayMode");
    private GameClock _clock = new();
    private FixedTimestep _fixed = new(session.Project.FixedTimestep);
    private string? _pendingScene;
    private bool _freshScene;
    private (string Name, Action<Scene> Build)? _pendingBuild;
    private bool _quitRequested;
    private bool _stepRequested;
    private string? _playScenePath;

    public PlayState State { get; private set; } = PlayState.Editing;

    public bool IsPlaying => State != PlayState.Editing;

    public Scene? PlayScene { get; private set; }

    /// <summary>The scene panels should display: the play copy while playing, otherwise the edit scene.</summary>
    public Scene ActiveScene => PlayScene ?? session.Scene;

    /// <summary>What the user marked to stay after <see cref="Stop"/>.</summary>
    public KeptChanges Kept { get; } = new(session);

    /// <summary>
    /// Whether something about this object of the running game can be kept: it is in the edited scene, or was made while that scene
    /// plays. A scene the game went on to has a file of its own.
    /// </summary>
    public bool CanKeep(GameObject gameObject) => IsPlaying && (!Kept.IsMade(gameObject) || (_playScenePath is { } path && path == session.ScenePath) || (_playScenePath is null && session.ScenePath is null));

    /// <summary>Input seen by the running game. The editor feeds it only while the Game view has focus.</summary>
    public InputState Input { get; } = new();

    /// <summary>Time of the running game (starts at zero on Play).</summary>
    public FrameTime Time => _clock.Current;

    /// <summary>Creates the diagnostics of a play session (set by the editor; null runs without diagnostics).</summary>
    public Func<Runtime.RuntimeDiagnostics>? CreateDiagnostics { get; set; }

    /// <summary>Metrics, budgets, debug drawing and console commands of the running game; null while editing.</summary>
    public Runtime.RuntimeDiagnostics? Diagnostics { get; private set; }

    /// <summary>True when the last <see cref="Tick"/> advanced the game (not paused); the host then ends the diagnostics frame after rendering.</summary>
    public bool AdvancedThisFrame { get; private set; }

    /// <exception cref="InvalidOperationException">Already playing.</exception>
    public void Play()
    {
        if (IsPlaying)
        {
            throw new InvalidOperationException("Already in Play Mode.");
        }

        var copy = session.Serializer.Deserialize(session.Capture(), session.ScenePath ?? session.Scene.Name);
        foreach (var diagnostic in copy.Diagnostics)
        {
            LogCopyDiagnostic(_logger, diagnostic.ToString());
        }

        _clock = new GameClock();
        _fixed = new FixedTimestep(session.Project.FixedTimestep);
        (_pendingScene, _pendingBuild) = (null, null);
        _quitRequested = false;
        Application.QuitRequested += OnQuitRequested;
        Input.ReleaseAll();
        Diagnostics = CreateDiagnostics?.Invoke();
        Diagnostics?.Install(); // before the scene starts, so Start() can already draw and register commands
        ContentBundles.SetHost(new Runtime.ContentBundleHost(session.Assets, session.Registry, loggerFactory.CreateLogger("Bundles"))); // as a built game has
        Save.SetFolder(SaveFolder); // apart from what the built game keeps on this computer
        _themes = UI.UIThemeFiles.Load(session.Assets); // after the saves: the player's choice is there
        Runtime.GameLanguages.Load(session.Assets, loggerFactory.CreateLogger("Language"));
        Story.Begin();
        Application.GameName = session.Project.Name;
        Application.GameVersion = session.Project.Version ?? "";
        Kept.Clear();
        _playScenePath = session.ScenePath;
        Start(copy.Scene);
        State = PlayState.Playing;
        LogEntered(_logger, copy.Scene.Name);
    }

    /// <summary>The running game begins again, from the scene as it is in the editor now.</summary>
    public void StartOver()
    {
        if (IsPlaying)
        {
            Stop();
            Play();
        }
    }

    public void Stop()
    {
        if (!IsPlaying)
        {
            return;
        }

        Application.QuitRequested -= OnQuitRequested;
        PlayScene?.Unload(); // its components dispose the bundles they loaded
        (PlayScene, _freshScene) = (null, false);
        _pendingBuild = null; // holds game code: it must not outlive Play Mode (hot reload unloads that code)
        Save.SetFolder(null);
        Language.Load([]); // the editor speaks its own
        Story.Begin();
        ContentBundles.SetHost(null);
        Screen.SetHost(null);
        Diagnostics?.Uninstall();
        Diagnostics = null;
        AdvancedThisFrame = false;
        State = PlayState.Editing;
        _stepRequested = false;
        LogExited(_logger);
        KeepWhatWasMarked();
    }

    private void KeepWhatWasMarked()
    {
        try
        {
            var (done, lost) = Kept.Apply();
            if (done.Count > 0)
            {
                var what = string.Join(", ", done);
                LogKept(_logger, what);
            }

            foreach (var reference in lost)
            {
                LogReferenceLost(_logger, reference);
            }
        }
        catch (Exception ex) when (ex is SerializationException or Newtonsoft.Json.JsonException or InvalidOperationException)
        {
            LogNotKept(_logger, ex);
        }
    }

    /// <summary>What games played in the editor keep (<see cref="Save"/>).</summary>
    private string SaveFolder => Path.Combine(session.Project.RootDirectory, "Library", "Saves");

    public bool HasSaves => Directory.Exists(SaveFolder) && Directory.EnumerateFiles(SaveFolder).Any();

    /// <summary>Forgets what games played in the editor kept, to start as a new player does.</summary>
    public void ClearSaves()
    {
        try
        {
            Directory.Delete(SaveFolder, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // nothing was kept yet
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogSavesNotCleared(_logger, ex, SaveFolder);
        }
    }

    public void TogglePause()
    {
        if (IsPlaying)
        {
            State = State == PlayState.Paused ? PlayState.Playing : PlayState.Paused;
        }
    }

    /// <summary>Advances exactly one fixed step and one frame on the next <see cref="Tick"/>; a running game is paused with it.</summary>
    public void Step()
    {
        if (IsPlaying)
        {
            (State, _stepRequested) = (PlayState.Paused, true);
        }
    }

    /// <summary>
    /// Advances the running game by measured real time. Call once per editor frame. An error of a script is logged by its scene; one
    /// that comes from elsewhere (a system, code building a scene) ends this frame, and the game goes on with the next.
    /// </summary>
    public void Tick(double elapsedSeconds)
    {
        try
        {
            Advance(elapsedSeconds);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogFrameFailed(_logger, ex);
        }
    }

    private void Advance(double elapsedSeconds)
    {
        AdvancedThisFrame = false;
        if (PlayScene is null)
        {
            return;
        }

        if (State == PlayState.Paused && !_stepRequested)
        {
            return;
        }

        AdvancedThisFrame = true;
        Diagnostics?.BeginFrame();
        using var sample = Core.Diagnostics.Profiler.Sample("PlayMode");
        FrameTime time;
        int steps;
        if (_stepRequested)
        {
            _stepRequested = false;
            time = _clock.Advance(_fixed.StepSeconds);
            steps = 1;
        }
        else
        {
            _clock.TimeScale = PlayScene.TimeScale; // Time.TimeScale set by game code (pause menus, slow motion)
            time = _clock.Advance(elapsedSeconds);
            steps = _fixed.Accumulate(time.DeltaTime);
            time = time with { BehindStep = 1f - _fixed.Alpha };
        }

        Screen.SetHost((ViewportSize, SafeInsets));

        // The UI goes first and takes the keyboard and mouse it uses away from gameplay, as in the standalone runtime.
        if (UI.UISystem.For(PlayScene) is { } ui && ViewportSize is { X: > 0, Y: > 0 })
        {
            ui.Update(Input, ViewportSize, PixelsPerPoint, time.UnscaledDeltaTime, SafeInsets);
        }

        for (var i = 0; i < steps; i++)
        {
            PlayScene.FixedUpdate(_fixed.StepSeconds);
        }

        PlayScene.Update(time);
        Save.Tick();
        if (_quitRequested)
        {
            Stop(); // after the frame: game code asked to quit
            return;
        }

        if (_pendingScene is { } path)
        {
            _pendingScene = null;
            LoadPlayScene(path);
        }
        else if (_pendingBuild is { } build)
        {
            _pendingBuild = null;
            BuildPlayScene(build.Name, build.Build);
        }
    }

    /// <summary>Saves the running game before game code is swapped (null when not playing).</summary>
    public PlaySnapshot? Capture() => PlayScene is { } scene
        ? new PlaySnapshot(
            session.Serializer.Serialize(scene),
            scene.Name,
            scene.FindObjectsOfType<MissionRunner>().Where(r => r.Missions is not null).ToDictionary(r => r.Id, r => r.Missions!.Save()))
        : null;

    /// <summary>
    /// Continues the game from a snapshot after game code was reloaded. Serialized fields, transforms, runtime-spawned
    /// objects, the clock and mission progress survive; components run Awake/Start again; private fields and statics reset.
    /// </summary>
    public void Restore(PlaySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (PlayScene is null)
        {
            return;
        }

        var result = session.Serializer.Deserialize(snapshot.Json, snapshot.Name);
        foreach (var diagnostic in result.Diagnostics)
        {
            LogCopyDiagnostic(_logger, diagnostic.ToString());
        }

        foreach (var runner in result.Scene.FindObjectsOfType<MissionRunner>())
        {
            if (snapshot.Missions.TryGetValue(runner.Id, out var missions))
            {
                runner.ResumeOnStart(missions);
            }
        }

        // The copy is a new scene: re-mark what was DontDestroyOnLoad (the flag is not saved in scene files).
        var persistent = PlayScene.PersistentObjects.Select(g => g.Id).ToHashSet();
        foreach (var root in result.Scene.RootObjects.Where(r => persistent.Contains(r.Id)))
        {
            root.DontDestroyOnLoad();
        }

        PlayScene.Unload();
        Input.ReleaseAll();
        Start(result.Scene);
        LogCodeReloaded(_logger);
    }

    /// <summary>Hot-reloads running mission scripts whose source changed; returns how many were swapped in.</summary>
    public int ReloadMissionScripts(IEnumerable<Guid> changedScripts)
    {
        var changed = changedScripts.ToHashSet();
        return PlayScene is null ? 0 : PlayScene.FindObjectsOfType<MissionRunner>().Count(r => changed.Contains(r.Script.Guid) && r.Reload());
    }

    /// <summary>
    /// True once after a play scene started (Play, or a scene switch): the Game view draws that frame black, as the
    /// runtime does, because the scene has not run a frame yet (objects that hide or build their UI in their first
    /// frame would show half set up).
    /// </summary>
    public bool TakeFreshScene()
    {
        var fresh = _freshScene;
        _freshScene = false;
        return fresh;
    }

    /// <summary>Services <see cref="SceneManager.LoadScene"/> inside Play Mode; only the play copy changes.</summary>
    public void RequestLoad(string path)
    {
        session.Project.ResolveAsset(path);
        (_pendingScene, _pendingBuild) = (path, null);
    }

    /// <summary>Services <see cref="SceneManager.LoadScene(string, Action{Scene})"/> inside Play Mode (the latest request wins).</summary>
    public void RequestBuild(string name, Action<Scene> build) => (_pendingScene, _pendingBuild) = (null, (name, build));

    private void BuildPlayScene(string name, Action<Scene> build)
    {
        var scene = new Scene(name);
        try
        {
            build(scene);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            scene.Unload();
            LogLoadFailed(_logger, ex, name);
            return;
        }

        _playScenePath = "(built)"; // no scene of the project
        Start(scene, carryFrom: PlayScene);
    }

    public void RequestLoad(AssetRef scene) =>
        RequestLoad(session.Assets.GetAssetType(scene.Guid) == Serialization.AssetTypes.Scene && session.Assets.TryGetPath(scene.Guid, out var path)
            ? path
            : throw new ArgumentException($"{scene} is not a scene asset in this project.", nameof(scene)));

    private void LoadPlayScene(string path)
    {
        try
        {
            var result = session.Serializer.Deserialize(File.ReadAllText(session.Project.ResolveAsset(path)), path);
            _playScenePath = path.Replace('\\', '/');
            Start(result.Scene, carryFrom: PlayScene);
        }
        catch (Exception ex) when (ex is SerializationException or IOException or ArgumentException)
        {
            LogLoadFailed(_logger, ex, path);
        }
    }

    private void OnQuitRequested() => _quitRequested = true;

    private UI.UIThemeSet _themes = new();

    /// <summary>Audio output for Play Mode (owned by the editor); null plays nothing.</summary>
    public Audio.IAudioDevice? Audio { get; set; }

    /// <summary>Fonts, clipboard and assets for the game UI of play scenes (owned by the editor); null attaches no UI.</summary>
    public UI.UIServices? UIServices { get; set; }

    /// <summary>The editor's engine modules: each play scene is handed to them (<see cref="Runtime.ModuleIntegration.SceneLoaded"/>) before it starts.</summary>
    public IReadOnlyList<Scenes.IEngineModule> Modules { get; set; } = [];

    /// <summary>Size of the game's window, in the units of its mouse: the game UI lays out to it.</summary>
    public Mathematics.Vector2 ViewportSize { get; set; }

    /// <summary>Pixels the game is drawn with to one of these units; more than one on a phone.</summary>
    public float PixelsPerPoint { get; set; } = 1f;

    /// <summary>What the shown phone takes from its edges.</summary>
    public Mathematics.ScreenInsets SafeInsets { get; set; }

    /// <param name="carryFrom">The scene being replaced: its DontDestroyOnLoad objects move in, then it is unloaded.</param>
    private void Start(Scene scene, Scene? carryFrom = null)
    {
        scene.Logger = loggerFactory.CreateLogger($"Scene.{scene.Name}");
        scene.Input = Input;
        scene.Actions = carryFrom?.Actions ?? SceneInputActions.Create(loggerFactory.CreateLogger("Input"), session.Project.LoadInput); // a play session keeps one, scene to scene
        scene.PhysicsLayers = carryFrom?.PhysicsLayers ?? session.Project.Physics.ToLayers();
        scene.Loader = this;
        scene.Prefabs = session.Prefabs;
        scene.TextAssets = session.Prefabs;
        session.AttachWorldServices(scene);
        if (Audio is { } audio)
        {
            AudioSystem.Attach(scene, audio, new Runtime.AssetDatabaseReader(session.Assets));
        }

        if (UIServices is { } ui)
        {
            UI.UISystem.Attach(scene, ui with { Themes = _themes });
        }

        Runtime.ModuleIntegration.SceneLoaded(Modules, scene);

        carryFrom?.MovePersistentObjectsTo(scene);
        carryFrom?.Unload();
        PlayScene = scene;
        _freshScene = true;
        scene.Start();
    }

    [LoggerMessage(EventId = 5391, Level = LogLevel.Information, Message = "Kept from the game: {What}. Ctrl+Z takes it back.")]
    private static partial void LogKept(ILogger logger, string what);

    [LoggerMessage(EventId = 5392, Level = LogLevel.Warning, Message = "{Reference} pointed at something that was made while playing and is gone now. It points at what it did before the game, or at nothing.")]
    private static partial void LogReferenceLost(ILogger logger, string reference);

    [LoggerMessage(EventId = 5393, Level = LogLevel.Error, Message = "The changes marked in the game could not be kept")]
    private static partial void LogNotKept(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 5394, Level = LogLevel.Error, Message = "The game's frame ended with an error; it goes on with the next one")]
    private static partial void LogFrameFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 5390, Level = LogLevel.Error, Message = "Could not clear the saved games in '{Folder}'")]
    private static partial void LogSavesNotCleared(ILogger logger, Exception exception, string folder);

    [LoggerMessage(EventId = 4000, Level = LogLevel.Information, Message = "Play Mode: '{Scene}'")]
    private static partial void LogEntered(ILogger logger, string scene);

    [LoggerMessage(EventId = 4001, Level = LogLevel.Information, Message = "Play Mode stopped; edit scene restored")]
    private static partial void LogExited(ILogger logger);

    [LoggerMessage(EventId = 4002, Level = LogLevel.Warning, Message = "Play copy: {Diagnostic}")]
    private static partial void LogCopyDiagnostic(ILogger logger, string diagnostic);

    [LoggerMessage(EventId = 4004, Level = LogLevel.Information, Message = "Play Mode continues with the reloaded game code")]
    private static partial void LogCodeReloaded(ILogger logger);

    [LoggerMessage(EventId = 4003, Level = LogLevel.Error, Message = "Play Mode could not load scene '{Scene}'")]
    private static partial void LogLoadFailed(ILogger logger, Exception exception, string scene);
}
