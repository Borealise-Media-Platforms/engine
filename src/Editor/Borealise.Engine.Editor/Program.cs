// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Shell.Hub;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Borealise.Engine;
using Borealise.Engine.Core.Logging;
using Borealise.Engine.Editor;
using Borealise.Engine.Platform;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

// Usage: Borealise.Engine.Editor [project dir or .brlsproj] [--play] [--gpu-validation]   (no project: the Project Hub opens)
// Automation (tests, docs): [--select ObjectName] [--frames N] [--screenshot out.png]  Crash reporting off: [--no-crash-reporter]
// Crashes leave a report (with editor.log) in %LOCALAPPDATA%/Borealise.Engine/Crashes/Editor (docs/engine/crash-reporting.md).
// DependencyLayout installs its assembly resolver from a module initializer, before this runs (the clean editor layout).
if (OperatingSystem.IsLinux())
{
    // These are empty until the folders exist, and the editor's files would land in whatever folder it was started from.
    foreach (var folder in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData })
    {
        _ = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.Create);
    }
}

var engineData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Borealise.Engine");
var editorLog = Path.Combine(engineData, "Logs", "editor.log");
if (Borealise.Engine.CrashReporting.CrashReporter.Run(args, new("Borealise.Engine Editor", Path.Combine(engineData, "Crashes", "Editor"), editorLog)) is { } crashHandlerExit)
{
    return crashHandlerExit; // BRLSCrashHandler.exe runs the editor from here on
}

var logs = new InMemoryLoggerProvider(capacity: 5000);
using var logHub = new LogHub().AddSink(logs).AddSink(new ConsoleLogSink()).AddSink(GameLog.Recent); // Recent: the game's own console in Play Mode
using var editorLogSink = FileLogSink.TryCreate(editorLog, out _); // a second editor keeps logging to its console only
if (editorLogSink is not null)
{
    logHub.AddSink(editorLogSink);
}
using var loggerFactory = LoggerFactory.Create(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(logHub)); // the hub filters per logger
GameLog.Factory = loggerFactory;
var logger = loggerFactory.CreateLogger("Editor");

var projectArg = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || args[i - 1] is not ("--frames" or "--screenshot" or "--select" or "--focus" or "--break" or "--edit" or "--build"))).FirstOrDefault();
var recent = new Borealise.Engine.Editor.Services.RecentProjects(Borealise.Engine.Editor.Services.RecentProjects.DefaultFile);
// A project from before profiles whose scenes mix 2D and 3D opens in the hub, which asks for its profile.
if (projectArg is null || HubWindow.NeedsProfileChoice(projectArg))
{
    (double, string?)? closeAfter = Value("--frames") is { } frames60 ? (double.Parse(frames60, CultureInfo.InvariantCulture) / 60, Value("--screenshot")) : null;
    if (HubApp.Run(recent, projectArg, closeAfter) is { } chosen)
    {
        HubApp.OpenEditor(chosen, args.Where(a => a is "--classic" or "--gpu-validation"));
    }

    return 0;
}

GameProject project;
try
{
    project = GameProject.Load(projectArg);
    if (project.NeedsProfileMigration && ProjectProfileMigration.Migrate(project) is { Inference: { } inference } migrated)
    {
        var (profileName, reason) = (Borealise.Engine.Modules.ProjectProfiles.DisplayName(migrated.Profile), inference.Describe());
        EditorLog.ProfileMigrated(logger, profileName, project.ProjectFile, reason);
    }

    try
    {
        if (Borealise.Engine.Build.ProjectVersion.Open(project.RootDirectory, new Version(Borealise.Engine.EngineVersion.Major, Borealise.Engine.EngineVersion.Minor, Borealise.Engine.EngineVersion.Patch, Borealise.Engine.EngineVersion.Build),
            Borealise.Engine.EngineVersion.Channel) is { } said)
        {
            EditorLog.OtherEngineVersion(logger, said);
        }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        EditorLog.ActionFailed(logger, ex, "Write down the engine's version"); // a project that cannot be written still opens
    }

    try
    {
        foreach (var package in Borealise.Engine.Build.EditorPackageImporter.TakeBackUnfinished(project))
        {
            EditorLog.PackageTakenBack(logger, package);
        }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
    {
        EditorLog.ActionFailed(logger, ex, "Take back an unfinished package import");
    }

    recent.Add(project.ProjectFile);
    LoggingSettings.Load(LoggingSettings.PathFor(project)).ApplyTo(logHub);
}
catch (Exception ex) when (ex is SerializationException or ProfileConflictException or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}

// Game components are compiled and loaded from the project's scripts project by ScriptReloadController.
var registry = Borealise.Engine.Build.EngineModuleSet.CreateRegistry(project.Profile); // only the profile's components: a 2D project cannot add a MeshRenderer

var options = new EditorOptions(
    Value("--frames") is { } frames ? int.Parse(frames, CultureInfo.InvariantCulture) : null,
    Value("--screenshot"),
    args.Contains("--play"),
    Value("--select"),
    Value("--focus"),
    [.. args.Select((a, i) => (a, i)).Where(p => p.a == "--break" && p.i + 1 < args.Length).Select(p => args[p.i + 1])],
    Value("--edit"),
    Value("--build"));

var windowOptions = new GameWindowOptions
{
    Title = "Borealise.Engine Editor",
    Width = 1600,
    Height = 900,
    GraphicsValidation = args.Contains("--gpu-validation"),
    FixedTimestep = project.FixedTimestep,
};

var app = new EditorApp(project, registry, loggerFactory, logs, logHub, options);
if (!args.Contains("--classic")) // the Avalonia shell; --classic: the ImGui workspace alone in a GLFW window
{
    return Borealise.Engine.Editor.Shell.ShellApp.Run(app, windowOptions) ? app.ExitCode : 4;
}

using var window = new GameWindow(windowOptions with { OpenGL = Borealise.Engine.Graphics.Vulkan.VulkanSupport.PrefersOpenGL(logger) && GameWindow.SupportsOpenGL() });
return RunGraphics(window, app) ? app.ExitCode : 4;

// Without Vulkan 1.3 and OpenGL 3.3 the editor cannot start; say why instead of crashing.
static bool RunGraphics(GameWindow window, IGameLoop loop)
{
    try
    {
        window.Run(loop);
        return true;
    }
    catch (Borealise.Engine.Graphics.GraphicsInitializationException ex)
    {
        Console.Error.WriteLine($"Graphics could not start: {ex.Message}");
        return false;
    }
}

string? Value(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}
