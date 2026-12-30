// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Microsoft.Extensions.Logging;
using Borealise.Engine.Assets;
using Borealise.Engine.Core.Timing;
using Borealise.Engine.ECS;
using Borealise.Engine.Graphics;
using Borealise.Engine.Platform;
using Borealise.Engine.Runtime.Loading;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Runtime;

/// <summary>Device factory supplied by the host; keeps the runtime independent of a specific graphics backend.</summary>
public delegate IGraphicsDevice GraphicsDeviceFactory(IGameWindow window, ILogger logger);

public sealed record GameRuntimeOptions
{
    /// <summary>Close after this many rendered frames (automated runs and build validation).</summary>
    public int? ExitAfterFrames { get; init; }

    /// <summary>PNG written from the last frame before an automatic exit.</summary>
    public string? ScreenshotPath { get; init; }

    /// <summary>Frame profiler bracketed by the runtime (the host makes it <see cref="Core.Diagnostics.Profiler.Current"/>); null when not profiling.</summary>
    public Core.Diagnostics.FrameProfiler? Profiler { get; init; }


    /// <summary>Content of an exported game: assets, index and compiled scripts come from its packages instead of the project folder.</summary>
    public GameContent? Content { get; init; }

    /// <summary>Metrics, budgets, debug drawing and console commands; null in Release builds without diagnostics.</summary>
    public RuntimeDiagnostics? Diagnostics { get; init; }

    /// <summary>In-game debug UI (development builds); requires <see cref="Diagnostics"/>.</summary>
    public IRuntimeOverlay? Overlay { get; init; }

    /// <summary>TrueType font of the debug UI; null for the built-in one.</summary>
    public string? DebugFontPath { get; init; }

    /// <summary>Skin meshes on the GPU (default); false skins them on the CPU (comparison, debugging).</summary>
    public bool GpuSkinning { get; init; } = true;

    /// <summary>Draw copies of a mesh and material with instanced draws (default); false draws each by itself.</summary>
    public bool GpuInstancing { get; init; } = true;

    /// <summary>Importers for a project played from its sources (the build tooling's full set); exports read imported content.</summary>
    public IReadOnlyList<IAssetImporter>? Importers { get; init; }

    /// <summary>The project's started engine modules, in startup order; those with scene passes draw the scenes.</summary>
    public IReadOnlyList<IEngineModule> Modules { get; init; } = [];

    /// <summary>Log entries shown in the debug console.</summary>
    public Core.Logging.InMemoryLoggerProvider? DebugLogs { get; init; }

    /// <summary>Debug UI window layout file.</summary>
    public string? DebugLayoutFile { get; init; }

    /// <summary>Console commands run once the debug UI is loaded (automation, e.g. "window profiler on").</summary>
    public IReadOnlyList<string> DebugCommands { get; init; } = [];
}

/// <summary>
/// Runs a game project without the editor: loads the startup scene, drives its lifecycle from the window
/// loop, renders it, and services <see cref="SceneManager.LoadScene"/>.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Resources are created in IGameLoop.Load and released in IGameLoop.Unload, while the window and graphics device exist.")]
public sealed partial class GameRuntime(
    GameProject project,
    ComponentRegistry registry,
    GraphicsDeviceFactory createDevice,
    ILoggerFactory loggerFactory,
    GameRuntimeOptions? options = null) : IGameLoop, ISceneLoader
{
    private readonly ILogger _logger = loggerFactory.CreateLogger("Runtime");
    private readonly GameRuntimeOptions _options = options ?? new GameRuntimeOptions();
    private IGameWindow _window = null!;
    private IGraphicsDevice _device = null!;
    private Renderer2D _renderer = null!;
    private StartupCanvas? _startup;
    private IReadOnlyList<IScreenLayer> _screenLayers = [];
    private InputActions.InputManager? _actions;
    private PhysicsLayers? _physicsLayers;
    private SortingLayers? _sortingLayers;
    private Graphics.Text.Font _uiFont = null!;
    private DebugTextRenderer? _debugText;
    private Texture2D? _engineLogo;
    private ResourceCache _resources = null!;
    private SceneRenderer _sceneRenderer = null!;
    private AssetDatabase _assets = null!;
    private SceneSerializer _serializer = null!;
    private PrefabProvider _prefabs = null!;
    private string? _pendingScene;
    private (string Name, Action<Scene> Build)? _pendingBuild;
    private int _frames;
    private bool _frameStarted;
    private IQuitFade? _quitFade;

    public Scene? CurrentScene { get; private set; }

    /// <summary>0 = clean exit; 1 = GPU resources leaked.</summary>
    public int ExitCode { get; private set; }

    public void Load(IGameWindow window)
    {
        _window = window;
        _device = createDevice(window, loggerFactory.CreateLogger("Graphics"));
        _renderer = new Renderer2D(_device);
        _uiFont = Graphics.Text.Font.LoadDefault();
        Application.QuitRequested += OnQuitRequested;
        var waiting = new List<string>();
        if (_options.Content is { } extra)
        {
            foreach (var result in extra.MountExtraContent(project.Content, Path.GetDirectoryName(Path.GetFullPath(extra.Directory))!))
            {
                LogExtraContent(_logger, result.Status == ExtraContentStatus.Failed ? LogLevel.Warning : LogLevel.Information, result.Name, result.Status, result.Detail ?? (result.Mod is { } mod ? $"{mod.Name} {mod.Version}".TrimEnd() : ""));
                if (result.Status == ExtraContentStatus.WaitingForKey)
                {
                    waiting.Add(Path.GetFileName(result.Name));
                }
            }
        }

        _assets = _options.Content is { } content ? AssetDatabase.OpenPackaged(content.Files)
            : AssetDatabase.OpenReadOnly(project.AssetsDirectory, _options.Importers, artifactsLibrary: Path.Combine(project.RootDirectory, "Library"));
        foreach (var diagnostic in _assets.Diagnostics)
        {
            LogAssetDiagnostic(_logger, diagnostic.Path, diagnostic.Message);
        }

        _serializer = new SceneSerializer(registry, _assets);
        _prefabs = new PrefabProvider(_serializer, _assets, loggerFactory.CreateLogger("Prefabs"));
        ContentBundles.SetHost(new ContentBundleHost(_assets, registry, loggerFactory.CreateLogger("Bundles")));
        if (_options.Content is { } packaged)
        {
            DownloadableContent.SetHost(new DownloadableContentHost(packaged, _assets, waiting, _logger));
        }

        _resources = new ResourceCache(_device, _assets, loggerFactory.CreateLogger("Resources"));
        if (_options.Content is not null && project.Streaming.Textures)
        {
            _resources.EnableTextureStreaming(new TextureStreamingOptions(project.Streaming.TextureBudgetMB * 1024L * 1024L, UnusedFrames));
        }
        _sceneRenderer = new SceneRenderer(_renderer, _resources, _logger,
            ModuleIntegration.CreatePasses(_options.Modules, _renderer, _resources, loggerFactory, new RenderSettings(_options.GpuSkinning, _options.GpuInstancing)));
        _screenLayers = ModuleIntegration.CreateScreenLayers(_options.Modules, new ScreenServices(window, _renderer, _resources, _assets, _uiFont));
        Application.SetHostWindow(new RuntimeWindow(window, _device, _assets));
        Application.GameName = project.Name;
        Application.GameVersion = project.Version ?? "";
        Save.SetFolder(SaveFolder(project.Name));
        GameLanguages.Load(_assets, loggerFactory.CreateLogger("Language")); // after the saves: the player's choice is there
        FileDialog.SetHost(SystemFileDialogs.Find());
        _drawOnDemand = project.Window.DrawOnDemand ?? project.Profile == Modules.ProjectProfile.App;
        window.FilesDropped += OnFilesDropped;
        LogStarting(_logger, project.Name, project.StartupScene);

        if (_options.Diagnostics is { } diagnostics)
        {
            diagnostics.Attach(new DiagnosticsTarget(_device, () => CurrentScene, _resources, _assets, _sceneRenderer, _options.Modules));
            ModuleIntegration.AddDiagnostics(_options.Modules, diagnostics.Collector, diagnostics.Commands, () => CurrentScene);
            diagnostics.Install();
            _options.Overlay?.Load(new RuntimeOverlayContext(
                _device, _renderer, diagnostics, window.Input,
                () => new OverlayDisplay(window.WindowWidth, window.WindowHeight, window.WindowWidth > 0 ? (float)window.FramebufferWidth / window.WindowWidth : 1f),
                () => CurrentScene,
                _options.DebugFontPath,
                _options.DebugLogs,
                _options.DebugLayoutFile));
            foreach (var line in _options.DebugCommands)
            {
                var result = diagnostics.Commands.Execute(line);
                LogDebugCommand(_logger, result.Success ? LogLevel.Information : LogLevel.Warning, line, result.Output);
            }
        }
        else
        {
            _options.Profiler?.BeginFrame();
        }

        // Loads over the next frames, behind the splash or loading screen. A broken startup scene is fatal;
        // later scene switches fall back to the current scene.
        StartPresentation();
    }

    public void FixedUpdate(float fixedDeltaTime)
    {
        StartFrame();
        using var sample = Core.Diagnostics.Profiler.Sample("FixedUpdate");
        CurrentScene?.FixedUpdate(fixedDeltaTime);
    }

    /// <summary>streaming.unusedSeconds in frames (at 60 frames per second: frames are what the device counts).</summary>
    private long UnusedFrames => (long)(project.Streaming.UnusedSeconds * 60);

    public void Update(FrameTime time)
    {
        StartFrame();
        if (_quitFade is { } quitFade && quitFade.TickQuitFade(time.UnscaledDeltaTime))
        {
            _quitFade = null;
            _window.Close(); // the audio is silent: the window closes now, not when the quit was asked
        }
        using var sample = Core.Diagnostics.Profiler.Sample("Update");
        _resources.Update();
        if (_unloadUnusedAt is { } at && _device.FrameNumber >= at)
        {
            _unloadUnusedAt = null;
            _resources.UnloadUnused(UnusedFrames); // what the previous scene used and this one does not
        }

        _window.Clock.TimeScale = CurrentScene?.TimeScale ?? 1f; // the window's loop scales the next frame and its fixed steps
        if (UpdateLoading(time))
        {
            if (_pendingScene is { } queued && !_loadIsStartup)
            {
                _pendingScene = null;
                BeginLoad(queued, startup: false); // a newer request replaces the load in progress
            }

            return; // gameplay is frozen while a scene loads or the splash shows
        }

        if (CurrentScene is { } scene)
        {
            // Before gameplay: input a screen layer takes (focused text field, pointer over UI) reads as released for scripts.
            foreach (var layer in _screenLayers)
            {
                layer.Update(scene, time.UnscaledDeltaTime);
            }
        }

        CurrentScene?.Update(time);
        Save.Tick();
        if (_pendingScene is { } path)
        {
            _pendingScene = null;
            BeginLoad(path, startup: false);
        }
        else if (_pendingBuild is { } build)
        {
            _pendingBuild = null;
            Build(build.Name, build.Build);
        }
    }

    public void Render(FrameTime time, float interpolation)
    {
        _draws--;
        Application.FrameDrawn();
        StartFrame();
        var gpu = _options.Diagnostics?.GpuTimer;
        var fresh = _freshScene;
        _freshScene = false;
        if (fresh)
        {
            _device.SetRenderTarget(null);
            _device.Clear(Mathematics.Color.Black); // just switched: what sets itself up in its first frame (hidden avatars, UI built then) would show unsettled for a frame
        }
        else if (CurrentScene is not null && !PresentationCoversScene)
        {
            using var sample = Core.Diagnostics.Profiler.Sample("Render");
            using var gpuScope = new GpuScope(gpu, "Scene");
            if (_window.WindowWidth > 0)
            {
                foreach (var camera in CurrentScene.World.Pool<Camera>().Components)
                {
                    camera.PixelsPerPoint = (float)_window.FramebufferWidth / _window.WindowWidth;
                }
            }

            _sceneRenderer.Render(CurrentScene, _window.FramebufferWidth, _window.FramebufferHeight);
            foreach (var layer in _screenLayers)
            {
                layer.Render(CurrentScene, _window.FramebufferWidth, _window.FramebufferHeight);
            }
        }

        RenderPresentation();

        // Frames run FixedUpdate* → Update → Render: a frame ends after rendering.
        if (_options.Diagnostics is { } diagnostics)
        {
            var view = CurrentScene?.MainCamera is { } main ? SceneRenderer.CreateView(main, _window.FramebufferWidth, _window.FramebufferHeight) : null;
            _device.SetRenderTarget(null);
            (_debugText ??= new DebugTextRenderer(_renderer)).Render(diagnostics.DrawBuffer.Commands, view, _window.FramebufferWidth, _window.FramebufferHeight);
            diagnostics.SceneRendered();
            if (_options.Overlay is { } overlay)
            {
                using var sample = Core.Diagnostics.Profiler.Sample("Debug Overlay");
                using var gpuScope = new GpuScope(gpu, "Debug Overlay");
                overlay.Render(CurrentScene?.MainCamera is { } camera ? SceneRenderer.CreateView(camera, _window.FramebufferWidth, _window.FramebufferHeight) : null, null);
            }

            diagnostics.EndFrame(time);
            _frameStarted = false;
        }
        else
        {
            _options.Profiler?.EndFrame();
            _options.Profiler?.BeginFrame();
        }

        if (!IsLoading && _splash is null && _loadingView is null)
        {
            _frames++; // --frames counts frames of the running game, not of loading or splash screens (fade-out included)
        }

        var exiting = _options.ExitAfterFrames is { } limit && _frames >= limit;
        if (exiting && _options.ScreenshotPath is { } path)
        {
            SaveScreenshot(path); // before presenting: the back buffer is gone afterwards
        }

        _device.Present();
        if (exiting)
        {
            var statistics = _sceneRenderer.Statistics;
            int Stat(string name) => statistics.GetValueOrDefault(name);
            var (sprites, culled, meshes, meshesCulled) = (Stat(RenderStatistics.SpritesDrawn), Stat(RenderStatistics.SpritesCulled), Stat(RenderStatistics.MeshesDrawn), Stat(RenderStatistics.MeshesCulled));
            var (skinned, instanced, draws) = (Stat(RenderStatistics.GpuSkinnedMeshes), Stat(RenderStatistics.InstancedMeshes), Stat(RenderStatistics.MeshDrawCalls));
            LogAutoExit(_logger, _frames, sprites, culled, meshes, meshesCulled, skinned, instanced, draws);
            _window.Close();
        }
    }

    /// <summary>The player's own folder for this game; a browser keeps it between visits (the web host's storage).</summary>
    private static string SaveFolder(string game) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        string.Concat(game.Split(Path.GetInvalidFileNameChars())) is { Length: > 0 } name ? name.TrimEnd('.', ' ') : "Game", "Saves");

    /// <summary>An app at rest: nobody asked for a frame, nothing loads, and the interface looks as it was last drawn.</summary>
    public bool Idle => _drawOnDemand && _draws <= 0 && !Application.FrameRequested && CurrentScene is { } scene && !_freshScene && !IsLoading && _splash is null && _loadingView is null
        && _pendingScene is null && _pendingBuild is null && _quitFade is null && _options.ExitAfterFrames is null && _screenLayers.All(l => !l.NeedsDraw(scene))
        && _options.Overlay?.TrySkipFrame() != false;

    public void Exposed() => _draws = 2;

    private void OnFilesDropped(IReadOnlyList<string> paths) => CurrentScene?.RunGameCode(() => Application.RaiseFilesDropped(paths), nameof(Application), nameof(Application.FilesDropped), "the window");

    public void Resize(int width, int height)
    {
        _draws = 3;
        _device.ResizeBackBuffer(width, height);
    }

    public void Unload()
    {
        if (_device is null)
        {
            return; // the graphics device could not be created; Load created nothing else
        }

        StopPresentation();
        Application.QuitRequested -= OnQuitRequested;
        Application.SetHostWindow(null);
        Save.SetFolder(null); // writes what is left
        FileDialog.SetHost(null);
        _window.FilesDropped -= OnFilesDropped;
        DownloadableContent.SetHost(null);
        ContentBundles.SetHost(null);

        _options.Overlay?.Dispose();
        _options.Diagnostics?.Uninstall();
        CurrentScene?.Unload();
        _sceneRenderer?.Dispose();
        foreach (var layer in _screenLayers)
        {
            layer.Dispose();
        }

        _startup?.Dispose();
        _uiFont?.Dispose();
        _debugText?.Dispose();
        _engineLogo?.Dispose();
        _resources?.Dispose();
        _renderer?.Dispose();
        if (_device.Resources.LiveCount > 0)
        {
            ExitCode = 1;
            LogLeaks(_logger, _device.Resources.LiveCount);
        }

        _device.Dispose();
    }

    private void OnQuitRequested()
    {
        if (Application.QuitFadeSeconds > 0f && CurrentScene?.Systems.Systems.OfType<IQuitFade>().FirstOrDefault() is { } fade)
        {
            _quitFade = fade;
            fade.BeginQuitFade(Application.QuitFadeSeconds); // the scene keeps running until it is silent
            return;
        }

        _window.Close();
    }

    /// <summary>Queues a scene switch for the end of the current frame.</summary>
    /// <exception cref="ArgumentException">The path escapes the Assets folder.</exception>
    public void RequestLoad(string path)
    {
        project.ResolveAsset(path);
        (_pendingScene, _pendingBuild) = (path, null);
    }

    /// <summary>Queues a switch to a scene built in code for the end of the current frame (the latest request wins).</summary>
    public void RequestBuild(string name, Action<Scene> build) => (_pendingScene, _pendingBuild) = (null, (name, build));

    /// <summary>Streamed textures still decoding (<see cref="SceneManager.PendingAssetLoads"/>).</summary>
    public int PendingAssetLoads => _resources?.PendingLoads ?? 0;

    /// <summary>Builds and starts a scene from code; a build that throws is logged and the running scene stays.</summary>
    private void Build(string name, Action<Scene> build)
    {
        var scene = new Scene(name);
        try
        {
            build(scene);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            scene.Unload();
            LogSceneSwitchFailed(_logger, ex, name);
            return;
        }

        _load?.Cancel(); // a file load requested earlier is replaced
        _load?.Dispose();
        _load = null;
        SwitchTo(scene);
        _unloadUnusedAt = _device.FrameNumber + UnusedFrames;
    }

    /// <exception cref="ArgumentException">The reference is not a scene asset of this project.</exception>
    public void RequestLoad(AssetRef scene) =>
        RequestLoad(_assets.GetAssetType(scene.Guid) == AssetTypes.Scene && _assets.TryGetPath(scene.Guid, out var path)
            ? path
            : throw new ArgumentException($"{scene} is not a scene asset in this project.", nameof(scene)));

    /// <summary>The first callback of a frame starts diagnostics and lets the overlay take its input before gameplay reads it.</summary>
    private void StartFrame()
    {
        if (_frameStarted || _options.Diagnostics is null)
        {
            return;
        }

        _frameStarted = true;
        _options.Diagnostics.BeginFrame();
        _options.Overlay?.BeginFrame();
    }

    /// <summary>A scene switched in during this frame's update; its first frame is drawn black.</summary>
    private bool _drawOnDemand;
    private int _draws = 3; // frames to draw though nothing changed: the first ones, and after the window was resized or uncovered
    private bool _freshScene;

    private void SwitchTo(Scene next)
    {
        next.Logger = loggerFactory.CreateLogger($"Scene.{next.Name}");
        next.Input = _window.Input;
        next.Actions = _actions ??= SceneInputActions.Create(loggerFactory.CreateLogger("Input"), project.LoadInput);
        next.PhysicsLayers = _physicsLayers ??= project.Physics.ToLayers(); // what a script changes stays from scene to scene
        next.SortingLayers = _sortingLayers ??= project.Sorting.ToLayers();
        next.Loader = this;
        next.Prefabs = _prefabs;
        next.TextAssets = _prefabs;
        next.AssetReader = new AssetDatabaseReader(_assets, _options.Content);
        ModuleIntegration.SceneLoaded(_options.Modules, next);
        foreach (var layer in _screenLayers)
        {
            layer.SceneLoaded(next);
        }

        // DontDestroyOnLoad objects move in once the new scene's services exist, before the old scene is torn down.
        _freshScene = true;
        CurrentScene?.MovePersistentObjectsTo(next);
        CurrentScene?.Unload();
        CurrentScene = next;
        next.Start();
        LogSceneStarted(_logger, next.Name, next.GameObjects.Count);
    }

    private void SaveScreenshot(string path)
    {
        _device.SetRenderTarget(null);
        var pixels = new byte[_device.BackBufferWidth * _device.BackBufferHeight * 4];
        _device.ReadPixels(pixels);
        using var stream = File.Create(path);
        new StbImageWriteSharp.ImageWriter().WritePng(pixels, _device.BackBufferWidth, _device.BackBufferHeight, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, stream);
    }

    [LoggerMessage(EventId = 3107, Message = "> {Command}: {Output}")]
    private static partial void LogDebugCommand(ILogger logger, LogLevel level, string command, string output);

    [LoggerMessage(EventId = 3106, Level = LogLevel.Warning, Message = "Asset {Path}: {Message}")]
    private static partial void LogAssetDiagnostic(ILogger logger, string path, string message);

    [LoggerMessage(EventId = 3100, Level = LogLevel.Information, Message = "Starting '{Project}' with scene '{Scene}'")]
    private static partial void LogStarting(ILogger logger, string project, string scene);

    [LoggerMessage(EventId = 3101, Level = LogLevel.Information, Message = "Scene '{Scene}' running with {Count} objects")]
    private static partial void LogSceneStarted(ILogger logger, string scene, int count);

    [LoggerMessage(EventId = 3102, Message = "{File}: {Path}: {Message}")]
    private static partial void LogSceneDiagnostic(ILogger logger, LogLevel level, string file, string path, string message);

    [LoggerMessage(EventId = 3103, Level = LogLevel.Error, Message = "Could not load scene '{Scene}'; staying in the current scene")]
    private static partial void LogSceneSwitchFailed(ILogger logger, Exception exception, string scene);

    [LoggerMessage(EventId = 3104, Level = LogLevel.Information, Message = "Exiting after {Frames} frames ({Drawn} sprites drawn, {Culled} culled; {Meshes} meshes drawn, {MeshesCulled} culled, {GpuSkinned} GPU-skinned, {Instanced} instanced in {DrawCalls} draws)")]
    private static partial void LogAutoExit(ILogger logger, int frames, int drawn, int culled, int meshes, int meshesCulled, int gpuSkinned, int instanced, int drawCalls);

    [LoggerMessage(EventId = 3109, Message = "Extra content {Name}: {Status} {Detail}")]
    private static partial void LogExtraContent(ILogger logger, LogLevel level, string name, ExtraContentStatus status, string detail);

    [LoggerMessage(EventId = 3105, Level = LogLevel.Error, Message = "{Count} GPU resources leaked")]
    private static partial void LogLeaks(ILogger logger, int count);
}

/// <summary>Mounts DLC with server-provided keys for <see cref="DownloadableContent"/>, and merges its asset index.</summary>
internal sealed partial class DownloadableContentHost(GameContent content, AssetDatabase assets, List<string> waiting, ILogger logger) : IDownloadableContentHost
{
    public IReadOnlyList<string> WaitingForKey => [.. waiting];

    public bool Mount(string fileName, ReadOnlySpan<byte> key, out string? problem)
    {
        IO.Packages.PackageEncryptionKey packageKey;
        try
        {
            packageKey = IO.Packages.PackageEncryptionKey.FromBytes(key);
        }
        catch (ArgumentException ex)
        {
            problem = ex.Message;
            return false;
        }

        var result = content.MountDlc(fileName, packageKey);
        if (result.Status != ExtraContentStatus.Mounted)
        {
            problem = result.Detail;
            return false;
        }

        try
        {
            assets.MergeExtraIndexes();
        }
        catch (InvalidDataException ex)
        {
            problem = ex.Message;
            return false;
        }

        waiting.RemoveAll(w => string.Equals(w, fileName, StringComparison.OrdinalIgnoreCase));
        LogMounted(logger, fileName);
        problem = null;
        return true;
    }

    [LoggerMessage(EventId = 3110, Level = LogLevel.Information, Message = "DLC {File} mounted with a provided key")]
    private static partial void LogMounted(ILogger logger, string file);
}

/// <summary>Assets for scene services (audio clips), through the asset database and its virtual file system.</summary>
/// <param name="content">An exported game's content, for assets that arrive after its start (<see cref="GameContent.Deferred"/>).</param>
public sealed class AssetDatabaseReader(AssetDatabase assets, GameContent? content = null) : IAssetReader
{
    public bool IsDeferred(AssetRef asset) =>
        content is { Deferred.Count: > 0 } && assets.Get(asset.Guid) is { } record && content.IsDeferred(AssetDatabase.AssetsEntryFolder + record.Path);

    public byte[] ReadAllBytes(AssetRef asset) => assets.ReadAllBytes(asset.Guid);

    public Stream OpenRead(AssetRef asset) => assets.OpenRead(asset.Guid);

    public string? GetImportSetting(AssetRef asset, string name) =>
        assets.GetSettings(asset.Guid)[name] is { Type: not Newtonsoft.Json.Linq.JTokenType.Null } value ? value.ToString() : null;
}
