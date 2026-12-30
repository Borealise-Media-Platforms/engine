// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Build;
using Borealise.Engine.Runtime;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

/// <summary>Recently opened projects (most recent first), kept per user.</summary>
public sealed class RecentProjects(string file)
{
    private const int Capacity = 12;

    public static string DefaultFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Borealise.Engine", "recent-projects.json");

    /// <summary>Project files that still exist; an unreadable list is treated as empty.</summary>
    public IReadOnlyList<string> Load()
    {
        try
        {
            return File.Exists(file)
                ? [.. JArray.Parse(File.ReadAllText(file)).Values<string>().OfType<string>().Where(File.Exists)]
                : [];
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public void Add(string projectFile) => Save([Path.GetFullPath(projectFile), .. Load().Where(p => !SamePath(p, projectFile))]);

    public void Remove(string projectFile) => Save([.. Load().Where(p => !SamePath(p, projectFile))]);

    private void Save(IEnumerable<string> projects)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, new JArray(projects.Take(Capacity)).ToString(Formatting.Indented));
    }

    private static bool SamePath(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}

/// <summary>
/// Builds, validates and runs exported games from the editor without blocking it: work runs on a background task,
/// progress goes to the log (the Console), and <see cref="Update"/> (called each editor frame) finishes up on the
/// main thread.
/// </summary>
public sealed partial class BuildController(GameProject project, ILoggerFactory loggerFactory) : IDisposable
{
    private readonly ILogger _logger = loggerFactory.CreateLogger("Build");
    private readonly Stopwatch _clock = new();
    private Task<IReadOnlyList<BuildDiagnostic>>? _validation;
    private Task<BuildResult>? _build;
    private CancellationTokenSource? _stop;
    private readonly Lock _stepsLock = new();
    private readonly List<(BuildStage Stage, TimeSpan From)> _steps = [];
    private TimeSpan? _stepsEnd;
    private Process? _game;
    private LocalSite? _site;
    private Task<BundleResult>? _bundle;
    private bool _runWhenDone;
    private WebPublisher? _web;
    private AndroidPublisher? _android;
    private AndroidRunner? _phone;

    /// <summary>Profile used by <see cref="StartBuild"/>; defaults to "release" (or the first profile).</summary>
    public string Profile { get; set; } = project.EffectiveBuildProfiles.FirstOrDefault(p => p.Name == "release")?.Name ?? project.EffectiveBuildProfiles[0].Name;

    /// <summary>
    /// Scripting backend for builds started here ("jit" or "aot"), overriding the profile's without changing the
    /// project file; null uses the profile's.
    /// </summary>
    public string? ScriptingBackend { get; set; }

    /// <summary>Obfuscate the game's compiled code on build. Off by default, as in brls: data types that go through code of your own may need <c>[Obfuscation]</c> first. The private rename map stays in the build folder.</summary>
    public bool Obfuscate { get; set; }

    /// <summary>Naming scheme when <see cref="Obfuscate"/> is on: "letters" (short ASCII) or "unicode" (accented-I glyphs).</summary>
    public string ObfuscationScheme { get; set; } = "unicode";

    /// <summary>Builds to try and not to give away: quicker, bigger, into <c>Builds/quick</c>.</summary>
    public bool Quick { get; set; }

    /// <summary>A game is being built, which <see cref="Cancel"/> stops.</summary>
    public bool IsBuilding => _build is not null;

    /// <summary>The stages of the build that runs, or ran last, and how long each took; the last one of a build that runs is still going on.</summary>
    public IReadOnlyList<(BuildStage Stage, TimeSpan Took)> Steps
    {
        get
        {
            lock (_stepsLock)
            {
                var end = _stepsEnd ?? _clock.Elapsed;
                return [.. _steps.Select((s, i) => (s.Stage, (i + 1 < _steps.Count ? _steps[i + 1].From : end) - s.From))];
            }
        }
    }

    /// <summary>The last build was stopped by <see cref="Cancel"/>.</summary>
    public bool WasCancelled { get; private set; }

    /// <summary>How much bigger the last build is than the one it took the place of; null without one.</summary>
    public long? Grew { get; private set; }

    /// <summary>The game started from here is still running.</summary>
    public bool GameIsRunning => _game is { HasExited: false };

    /// <summary>Stops the build. The game built before stays as it is.</summary>
    public void Cancel() => _stop?.Cancel();

    /// <summary>Closes the game that was started from here: its files cannot be replaced while it runs.</summary>
    public void CloseGame()
    {
        if (_game is { HasExited: false } game)
        {
            game.Kill(entireProcessTree: true);
            _ = game.WaitForExit(5000);
        }
    }

    /// <summary>The backend the next build uses: <see cref="ScriptingBackend"/>, else the profile's.</summary>
    public string EffectiveScriptingBackend =>
        ScriptingBackend ?? project.EffectiveBuildProfiles.FirstOrDefault(p => p.Name == Profile)?.ScriptingBackend ?? "jit";

    public bool IsBusy => _build is not null || _validation is not null || _bundle is not null || _web is { IsWorking: true } || _android is { IsWorking: true } || _phone is { IsWorking: true };

    /// <summary>Publish for the Browser: the build, the ZIP and the tools they need.</summary>
    public WebPublisher Web => _web ??= new WebPublisher(project, Report, zip => LogWebReady(_logger, zip), () => WebPublishWork.For(project, _web!.SiteDirectory, _logger));

    /// <exception cref="InvalidOperationException">A build or validation is already running.</exception>
    public void StartWebPublish()
    {
        EnsureIdle();
        Web.Start();
    }

    /// <summary>Publish for Android: the build, the APK and the tools they need.</summary>
    public AndroidPublisher Android => _android ??= new AndroidPublisher(project, Report, apk => LogAndroidReady(_logger, apk), () => AndroidPublishWork.For(project, _logger));

    /// <exception cref="InvalidOperationException">A build or validation is already running.</exception>
    public void StartAndroidPublish()
    {
        EnsureIdle();
        Android.Start();
    }

    /// <summary>Run on a Phone: the build, the phone and the game's log there.</summary>
    public AndroidRunner Phone => _phone ??= new AndroidRunner(project, Report, _ => LogOnPhone(_logger, _phone!.LastName ?? "the phone"), (level, text) => LogPhone(_logger, level, text), () => AndroidRunWork.For(project, _logger));

    /// <param name="remove">The user agreed to lose the game that is on the phone, and its saves.</param>
    /// <exception cref="InvalidOperationException">A build or validation is already running.</exception>
    public void StartOnPhone(bool remove)
    {
        EnsureIdle();
        if (remove)
        {
            Phone.RemoveAndRun();
        }
        else
        {
            Phone.Start();
        }
    }

    /// <summary>"Building (12 s)", "Validating (2 s)", or null when idle.</summary>
    public string? Status => _build is not null ? $"Building{(Steps is [.., var now] ? $": {now.Stage.Name()}" : "")} ({_clock.Elapsed.TotalSeconds:0} s)"
        : _validation is not null ? $"Validating ({_clock.Elapsed.TotalSeconds:0} s)"
        : _bundle is not null ? $"Packaging bundle ({_clock.Elapsed.TotalSeconds:0} s)"
        : _web?.Status ?? _android?.Status ?? _phone?.Status;

    /// <summary>The last content bundle built (<see cref="StartBundle"/>).</summary>
    public BundleResult? LastBundle { get; private set; }

    public BuildResult? LastBuild { get; private set; }

    public IReadOnlyList<BuildDiagnostic>? LastValidation { get; private set; }

    /// <summary>Output folder of <see cref="Profile"/>.</summary>
    public string OutputDirectory =>
        Quick ? project.ResolveProjectFile(Path.Combine("Builds", "quick")) : project.ResolveProjectFile(project.EffectiveBuildProfiles.FirstOrDefault(p => p.Name == Profile)?.OutputDirectory ?? Path.Combine("Builds", Profile));

    /// <exception cref="InvalidOperationException">A build or validation is already running.</exception>
    public void StartBuild(bool runWhenDone)
    {
        EnsureIdle();
        _runWhenDone = runWhenDone;
        var profile = Profile;
        var backend = ScriptingBackend;
        var obfuscation = Obfuscate ? new ObfuscationSettings { Scheme = ObfuscationScheme } : null;
        (WasCancelled, Grew, var quick) = (false, null, Quick);
        _before = (long?)BuildReport.Read(OutputDirectory)?["sizes"]?["total"];
        _clock.Restart();
        lock (_stepsLock)
        {
            _steps.Clear();
            _stepsEnd = null;
        }

        _stop?.Dispose();
        _stop = new CancellationTokenSource();
        var token = _stop.Token;
        _build = Task.Run(() => new GameBuilder(_logger).BuildAsync(project.ProjectFile, new BuildOptions { Profile = profile, ScriptingBackend = backend, Obfuscation = obfuscation, Quick = quick, Progress = Reached }, token), token);
    }

    private long? _before;

    private void Reached(BuildStage stage)
    {
        lock (_stepsLock)
        {
            _steps.Add((stage, _clock.Elapsed));
        }
    }

    /// <summary>Packages a prefab as a content bundle (<see cref="BundleBuilder"/>) in the background.</summary>
    /// <exception cref="InvalidOperationException">A build or validation is already running.</exception>
    public void StartBundle(BundleRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureIdle();
        _clock.Restart();
        _bundle = Task.Run(() => BundleBuilder.Build(project, request));
    }

    /// <exception cref="InvalidOperationException">A build or validation is already running.</exception>
    public void StartValidation()
    {
        EnsureIdle();
        _clock.Restart();
        _validation = Task.Run(() => new GameBuilder(_logger).ValidateProjectAsync(project.ProjectFile));
    }

    /// <summary>Completes finished work: reports diagnostics and the result, and starts the game if asked. Returns true when something finished.</summary>
    public bool Update()
    {
        if (_build is { IsCompleted: true } build)
        {
            _build = null;
            lock (_stepsLock)
            {
                _stepsEnd = _clock.Elapsed;
            }

            if (build.IsCanceled)
            {
                WasCancelled = true;
                LogCancelled(_logger);
                return true;
            }

            if (build.IsFaulted)
            {
                LogCrashed(_logger, build.Exception!.GetBaseException());
                return true;
            }

            var result = build.Result;
            LastBuild = result;
            Report(result.Diagnostics);
            if (result.Succeeded)
            {
                Grew = result.Bytes - _before;
                LogBuilt(_logger, result.Executable!, result.Duration.TotalSeconds);
                if (_runWhenDone)
                {
                    Run(result.Executable!, result.Profile!.Target);
                }
            }
            else
            {
                LogBuildFailed(_logger, result.Diagnostics.Count(d => d.Severity == BuildSeverity.Error));
            }

            return true;
        }

        if (_bundle is { IsCompleted: true } bundle)
        {
            _bundle = null;
            if (bundle.IsFaulted)
            {
                LogCrashed(_logger, bundle.Exception!.GetBaseException());
                return true;
            }

            LastBundle = bundle.Result;
            Report(bundle.Result.Diagnostics);
            if (bundle.Result.File is { } file)
            {
                LogBundled(_logger, bundle.Result.Assets, file);
            }
            else
            {
                LogBuildFailed(_logger, bundle.Result.Diagnostics.Count(d => d.Severity == BuildSeverity.Error));
            }

            return true;
        }

        if (_validation is { IsCompleted: true } validation)
        {
            _validation = null;
            if (validation.IsFaulted)
            {
                LogCrashed(_logger, validation.Exception!.GetBaseException());
                return true;
            }

            LastValidation = validation.Result;
            Report(validation.Result);
            var errors = validation.Result.Count(d => d.Severity == BuildSeverity.Error);
            var warnings = validation.Result.Count(d => d.Severity == BuildSeverity.Warning);
            LogValidated(_logger, errors, warnings);
            return true;
        }

        return false;
    }

    /// <summary>Starts the last successful build of <see cref="Profile"/>.</summary>
    /// <returns>False if that profile has not been built yet.</returns>
    public bool RunLastBuild()
    {
        var data = GamePackage.FindDataDirectory(OutputDirectory);
        if (data is null)
        {
            return false;
        }

        var package = GamePackage.Load(data);
        Run(Path.Combine(OutputDirectory, package.Target == WebExport.Target ? "index.html" : GameTargets.Executable(package.ExecutableName, package.Target)), package.Target);
        return true;
    }

    /// <summary>Stops what still builds, so that nothing goes on by itself after the editor.</summary>
    public void Dispose()
    {
        _stop?.Cancel();
        if (_build is { } build)
        {
            _ = ((IAsyncResult)build).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(6));
        }

        _stop?.Dispose();
        _site?.Dispose();
        _game?.Dispose(); // it goes on: somebody may be playing
        _web?.Dispose();
        _android?.Dispose();
        _phone?.Dispose();
    }

    /// <summary>Starts a game where it runs: here, or in the browser. One for another system can only be shown.</summary>
    private void Run(string executable, string target)
    {
        if (target == WebExport.Target)
        {
            _site?.Dispose();
            _site = null;
            try
            {
                _site = LocalSite.Start(Path.GetDirectoryName(executable)!);
                if (!Application.OpenUrl(_site.Address))
                {
                    LogNoBrowser(_logger, _site.Address.AbsoluteUri);
                }
            }
            catch (System.Net.HttpListenerException ex)
            {
                LogRunFailed(_logger, ex, executable);
            }

            return;
        }

        if (target != (OperatingSystem.IsWindows() ? GameTargets.Windows : GameTargets.Linux))
        {
            var (where, folder) = (target == GameTargets.Android ? "Android (Build > Run on a Phone tries it on one)" : target, Path.GetDirectoryName(executable)!);
            LogRunsElsewhere(_logger, where, folder);
            return;
        }

        try
        {
            _game?.Dispose();
            _game = Process.Start(new ProcessStartInfo(executable) { WorkingDirectory = Path.GetDirectoryName(executable)!, UseShellExecute = false });
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            LogRunFailed(_logger, ex, executable);
        }
    }

    private void Report(IEnumerable<BuildDiagnostic> diagnostics)
    {
        foreach (var diagnostic in diagnostics.Where(d => d.Severity != BuildSeverity.Info))
        {
            var text = diagnostic.ToString();
            LogDiagnostic(_logger, diagnostic.Severity == BuildSeverity.Error ? LogLevel.Error : LogLevel.Warning, text);
        }
    }

    private void EnsureIdle()
    {
        if (IsBusy)
        {
            throw new InvalidOperationException("A build or validation is already running.");
        }
    }

    [LoggerMessage(EventId = 5408, Level = LogLevel.Information, Message = "Ready for the browser: {Zip}")]
    private static partial void LogWebReady(ILogger logger, string zip);

    [LoggerMessage(EventId = 5409, Level = LogLevel.Information, Message = "Ready for Android: {Apk}")]
    private static partial void LogAndroidReady(ILogger logger, string apk);

    [LoggerMessage(EventId = 5413, Level = LogLevel.Information, Message = "The game runs on {Phone}; its log follows")]
    private static partial void LogOnPhone(ILogger logger, string phone);

    [LoggerMessage(EventId = 5414, Message = "Phone: {Text}")]
    private static partial void LogPhone(ILogger logger, LogLevel level, string text);

    [LoggerMessage(EventId = 5400, Message = "{Diagnostic}")]
    private static partial void LogDiagnostic(ILogger logger, LogLevel level, string diagnostic);

    [LoggerMessage(EventId = 5401, Level = LogLevel.Information, Message = "Build succeeded in {Seconds:0.0} s: {Executable}")]
    private static partial void LogBuilt(ILogger logger, string executable, double seconds);

    [LoggerMessage(EventId = 5410, Level = LogLevel.Information, Message = "The build was stopped; the game built before is as it was")]
    private static partial void LogCancelled(ILogger logger);

    [LoggerMessage(EventId = 5411, Level = LogLevel.Warning, Message = "No browser could be started. Open this address yourself: {Address}")]
    private static partial void LogNoBrowser(ILogger logger, string address);

    [LoggerMessage(EventId = 5412, Level = LogLevel.Information, Message = "This game does not run on this computer but on {Target}. It is in {Folder}")]
    private static partial void LogRunsElsewhere(ILogger logger, string target, string folder);

    [LoggerMessage(EventId = 5402, Level = LogLevel.Error, Message = "Build failed with {Errors} errors (see above)")]
    private static partial void LogBuildFailed(ILogger logger, int errors);

    [LoggerMessage(EventId = 5403, Level = LogLevel.Information, Message = "Validation finished: {Errors} errors, {Warnings} warnings")]
    private static partial void LogValidated(ILogger logger, int errors, int warnings);

    [LoggerMessage(EventId = 5404, Level = LogLevel.Error, Message = "The build tooling crashed")]
    private static partial void LogCrashed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 5406, Level = LogLevel.Information, Message = "Content bundle built: {Assets} assets in {File}")]
    private static partial void LogBundled(ILogger logger, int assets, string file);

    [LoggerMessage(EventId = 5405, Level = LogLevel.Error, Message = "Could not start {Executable}")]
    private static partial void LogRunFailed(ILogger logger, Exception exception, string executable);
}
