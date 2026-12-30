// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Build;
using Borealise.Engine.GameAssemblies;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Services;

public enum ScriptState
{
    /// <summary>The project has no C# scripts.</summary>
    None,
    Compiling,
    Ready,
    Failed,
}

/// <summary>
/// Keeps the editor's game code in sync with the scripts project: watches sources, compiles in the background, and
/// reloads. A reload saves the edit scene to JSON, swaps the component types in the registry, loads the scene back
/// (data, ids and selection survive; components whose class was removed become MissingComponent), and unloads the
/// previous generation. Static fields in game code reset on reload. In Play Mode the running game is saved and continued
/// the same way (see <see cref="PlayModeController.Restore"/>). Compile errors keep the last good code loaded and block
/// entering Play Mode.
/// </summary>
public sealed partial class ScriptReloadController : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CollectionCheckDelay = TimeSpan.FromSeconds(2);
    private const int MostCollectionChecks = 10;

    private readonly EditorSession _session;
    private readonly PlayModeController _playMode;
    private readonly ILogger _logger;
    private ScriptProject? _project;
    private readonly GameAssemblyHost _host = new();
    private readonly CancellationTokenSource _shutdown = new();
    private Task<ScriptBuildResult>? _build;
    private CancellationTokenSource? _stopBuild;
    private string? _sourceStampOfLastBuild;
    private string? _readyAssembly;
    private DateTime _nextPoll;
    private WeakReference? _unloading;
    private DateTime _collectionCheckAt;
    private int _collectionChecks;

    public ScriptReloadController(EditorSession session, PlayModeController playMode, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _playMode = playMode;
        _logger = logger;
        if (!FindProject())
        {
            return;
        }

        if (_project is null)
        {
            State = ScriptState.None;
        }
        else if (_project.IsBuildUpToDate())
        {
            _sourceStampOfLastBuild = _project.ComputeSourceStamp();
            _readyAssembly = _project.AssemblyPath; // loaded on the first Update, like any other build
        }
        else
        {
            StartBuild();
        }
    }

    public ScriptState State { get; private set; } = ScriptState.Compiling;

    /// <summary>Messages from the last build or load.</summary>
    public IReadOnlyList<ScriptDiagnostic> Diagnostics { get; private set; } = [];

    public GameCode? Code => _host.Current;

    /// <summary>
    /// The editor extensions of the loaded generation (<c>scripts.editorProject</c>, docs/editor/extensions.md); empty
    /// without one. Replaced before <see cref="Reloaded"/>: hold no instances of the old ones past it.
    /// </summary>
    public ExtensionCatalog Extensions { get; private set; } = ExtensionCatalog.Empty;

    /// <summary>Result of the last unload verification: true once the previous generation was collected; null until checked.</summary>
    public bool? LastUnloadCollected { get; private set; }

    /// <summary>True while a build runs or a finished build waits to be loaded.</summary>
    public bool IsBusy => State == ScriptState.Compiling || _readyAssembly is not null;

    /// <summary>Play Mode needs compiled, loaded game code (or a project without scripts).</summary>
    public bool CanEnterPlayMode => State is ScriptState.None or ScriptState.Ready && _readyAssembly is null;

    public string StatusText => State switch
    {
        ScriptState.None => "No C# scripts",
        ScriptState.Compiling => "Compiling scripts...",
        ScriptState.Failed => $"Scripts: {Words.Count(Diagnostics.Count(d => d.Severity == ScriptDiagnosticSeverity.Error), "error")}",
        _ when _readyAssembly is not null => InPlay == ReloadInPlay.WaitForStop && _playMode.IsPlaying ? "New code waits for Stop" : "Scripts compiled; reloading",
        _ => _reloadedInPlay && _playMode.IsPlaying ? "New code runs; private fields started anew" : $"Scripts: {Words.Count(Code?.ComponentTypes.Count ?? 0, "component")}",
    };

    /// <summary>Changed sources are compiled at once; off: with <see cref="Rebuild"/> only.</summary>
    public bool CompilesOnSave { get; set; } = true;

    /// <summary>What a reload does to a running game.</summary>
    public ReloadInPlay InPlay { get; set; }

    private bool _reloadedInPlay;

    /// <summary>Raised after game code was (re)loaded and the edit scene rebuilt with the new types.</summary>
    public event Action? Reloaded;

    /// <summary>Drives polling, build completion, deferred reloads and unload verification. Call once per editor frame.</summary>
    public void Update(DateTime utcNow)
    {
        if (_project is null)
        {
            if (_session.Project.Scripts?.Project is null || utcNow < _nextPoll)
            {
                return;
            }

            _nextPoll = utcNow + PollInterval;
            if (!FindProject() || _project is null)
            {
                return;
            }

            StartBuild(); // the project has got its first script (blocks made one), or its missing file is back
        }

        if (_build is { IsCompleted: true } build)
        {
            _stopBuild?.Dispose();
            (_build, _stopBuild) = (null, null);
            Complete(build);
        }

        _reloadedInPlay &= _playMode.IsPlaying;
        if (_readyAssembly is { } assembly && !(_playMode.IsPlaying && InPlay == ReloadInPlay.WaitForStop))
        {
            _readyAssembly = null;
            var startOver = _playMode.IsPlaying && InPlay == ReloadInPlay.StartOver;
            if (startOver)
            {
                _playMode.Stop();
            }

            Reload(assembly);
            _reloadedInPlay = _playMode.IsPlaying;
            if (startOver && State == ScriptState.Ready)
            {
                _playMode.Play();
            }
        }

        if (CompilesOnSave && utcNow >= _nextPoll)
        {
            _nextPoll = utcNow + PollInterval;
            if (_project.ComputeSourceStamp() != _sourceStampOfLastBuild && (_build is null || _stopBuild is not null))
            {
                StartBuild(); // in place of one that compiles what is no longer there
            }
        }

        // A full collection stops the picture for a moment: one at a time, and none while a game runs.
        if (_unloading is { } handle && utcNow >= _collectionCheckAt && !_playMode.IsPlaying)
        {
            var collected = GameAssemblyHost.IsCollected(handle, attempts: 1);
            if (collected || ++_collectionChecks >= MostCollectionChecks)
            {
                (_unloading, LastUnloadCollected) = (null, collected);
                if (!collected)
                {
                    LogNotCollected(_logger);
                }
            }
            else
            {
                _collectionCheckAt = utcNow + PollInterval;
            }
        }
    }

    /// <summary>A script was just saved here: it is looked at in the next frame instead of within a second.</summary>
    public void Saved() => _nextPoll = default;

    /// <summary>
    /// Picks up changed script settings of the project (an editor project an imported package created) and builds with
    /// them. A build already running finishes first; its sources then differ, so the next poll builds again.
    /// </summary>
    /// <exception cref="FileNotFoundException">A configured project file does not exist.</exception>
    public void ReloadProjectSettings()
    {
        var project = ScriptProject.ForEditor(_session.Project) ?? ScriptProject.For(_session.Project);
        if (project is null || project.ProjectFile == _project?.ProjectFile)
        {
            return;
        }

        _project = project;
        if (_build is null)
        {
            StartBuild();
        }
    }

    /// <summary>Whether the sources on the disk are not the ones last built; asked before the next poll would see it.</summary>
    public bool SourcesChanged => _project is not null && _project.ComputeSourceStamp() != _sourceStampOfLastBuild;

    /// <summary>Forces a build even if sources look unchanged.</summary>
    public void Rebuild()
    {
        if (_project is not null && _build is null)
        {
            StartBuild();
        }
    }

    public void Dispose()
    {
        _shutdown.Cancel();
        try
        {
            _build?.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // The build was cancelled; nothing to report while shutting down.
        }

        _stopBuild?.Dispose();
        _shutdown.Dispose();
    }

    /// <summary>
    /// Looks for the project the scripts are built with; editor extensions build with the scripts. False when its file is missing: told once, and
    /// <see cref="Update"/> looks again every second, so the editor stays open to put it right.
    /// </summary>
    private bool FindProject()
    {
        try
        {
            _project = ScriptProject.ForEditor(_session.Project) ?? ScriptProject.For(_session.Project);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (State != ScriptState.Failed || Diagnostics is not [{ Code: "SCRIPTS" } told] || told.Message != ex.Message)
            {
                Fail([new ScriptDiagnostic(ScriptDiagnosticSeverity.Error, "SCRIPTS", ex.Message)]);
            }

            return false;
        }
    }

    private void StartBuild()
    {
        _sourceStampOfLastBuild = _project!.ComputeSourceStamp();
        State = ScriptState.Compiling;
        LogCompiling(_logger, _project.ProjectFile);
        var project = _project;
        var before = _build;
        _stopBuild?.Cancel();
        _stopBuild?.Dispose();
        var stop = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        _stopBuild = project.ComputeRestoreStamp() is null ? null : stop; // with the engine's projects in it a stopped build costs more than it saves
        var token = stop.Token;
        _build = Task.Run(async () =>
        {
            if (before is not null)
            {
                await ((Task)before).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing); // both write the same files
            }

            token.ThrowIfCancellationRequested();
            return await ScriptCompiler.BuildAsync(project, before is not null, token).ConfigureAwait(false);
        }, CancellationToken.None); // it waits for the one before even when it is stopped itself: the next one waits for it alone
    }

    private void Complete(Task<ScriptBuildResult> build)
    {
        if (build.IsCanceled)
        {
            return;
        }

        if (build.IsFaulted)
        {
            Fail([new ScriptDiagnostic(ScriptDiagnosticSeverity.Error, "BUILD", build.Exception!.GetBaseException().Message)]);
            return;
        }

        var result = build.Result;
        Diagnostics = result.Diagnostics;
        foreach (var warning in result.Diagnostics.Where(d => d.Severity == ScriptDiagnosticSeverity.Warning))
        {
            LogDiagnostic(_logger, LogLevel.Warning, warning);
        }

        if (!result.Succeeded)
        {
            Fail(result.Diagnostics);
            return;
        }

        LogCompiled(_logger, result.Duration.TotalSeconds);
        _readyAssembly = result.AssemblyPath;
        State = ScriptState.Ready;
    }

    private void Reload(string assemblyPath)
    {
        var watch = Stopwatch.StartNew();
        var previous = _host.Current;

        // Save with the old types still registered, so every component can be written.
        var json = _session.Capture();
        var play = _playMode.Capture();

        var load = _host.Load(assemblyPath);
        if (load.Code is null || load.Code == previous)
        {
            Fail(load.Diagnostics);
            return;
        }

        var diagnostics = load.Diagnostics.Concat(GameAssemblyHost.Register(_session.Registry, previous, load.Code)).ToList();
        Extensions = ExtensionCatalog.Empty;
        if (_project!.EditorAssemblyName is { } editor)
        {
            // into the same generation: extensions see the game's types and unload with them
            var extensions = GameAssemblyHost.LoadInto(load.Code, editor + ".dll");
            diagnostics.AddRange(extensions.Diagnostics);
            if (extensions.Code is { } code)
            {
                Extensions = ExtensionCatalog.From(code.MainAssembly);
                diagnostics.AddRange(Extensions.Problems.Select(p => new ScriptDiagnostic(ScriptDiagnosticSeverity.Warning, "EXT001", p)));
            }
        }

        foreach (var diagnostic in diagnostics)
        {
            LogDiagnostic(_logger, diagnostic.Severity == ScriptDiagnosticSeverity.Error ? LogLevel.Error : LogLevel.Warning, diagnostic);
        }

        var restored = _session.Serializer.Deserialize(json, _session.ScenePath ?? _session.Scene.Name);
        foreach (var diagnostic in restored.Diagnostics.Where(d => d.Severity != DiagnosticSeverity.Info))
        {
            LogDiagnostic(_logger, LogLevel.Warning, diagnostic);
        }

        _session.ReplaceAfterScriptReload(restored.Scene);
        if (play is not null)
        {
            _playMode.Restore(play);
        }
        if (previous is not null)
        {
            _unloading = GameAssemblyHost.Unload(previous);
            (_collectionCheckAt, _collectionChecks) = (DateTime.UtcNow + CollectionCheckDelay, 0);
        }

        Diagnostics = diagnostics;
        State = diagnostics.Any(d => d.Severity == ScriptDiagnosticSeverity.Error) ? ScriptState.Failed : ScriptState.Ready;
        LogReloaded(_logger, load.Code.ComponentTypes.Count, watch.ElapsedMilliseconds);
        Reloaded?.Invoke();
    }

    private void Fail(IReadOnlyList<ScriptDiagnostic> diagnostics)
    {
        Diagnostics = diagnostics;
        State = ScriptState.Failed;
        foreach (var error in diagnostics.Where(d => d.Severity == ScriptDiagnosticSeverity.Error))
        {
            LogDiagnostic(_logger, LogLevel.Error, error);
        }
    }

    [LoggerMessage(EventId = 4100, Level = LogLevel.Information, Message = "Compiling {Project}...")]
    private static partial void LogCompiling(ILogger logger, string project);

    [LoggerMessage(EventId = 4101, Level = LogLevel.Information, Message = "Scripts compiled in {Seconds:0.0} s")]
    private static partial void LogCompiled(ILogger logger, double seconds);

    [LoggerMessage(EventId = 4102, Level = LogLevel.Information, Message = "Scripts reloaded: {Count} components ({Milliseconds} ms)")]
    private static partial void LogReloaded(ILogger logger, int count, long milliseconds);

    [LoggerMessage(EventId = 4103, Message = "{Diagnostic}")]
    private static partial void LogDiagnostic(ILogger logger, LogLevel level, object diagnostic);

    [LoggerMessage(EventId = 4104, Level = LogLevel.Warning, Message = "The code from before the last reload is still in memory, and stays there until the editor is restarted. Something holds on to its types: usually a static event of the engine or .NET that a component did not leave in OnDestroy, a console command it did not take back, or a timer, thread or task that still runs")]
    private static partial void LogNotCollected(ILogger logger);
}
