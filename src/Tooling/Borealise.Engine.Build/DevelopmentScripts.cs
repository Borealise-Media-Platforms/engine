// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Borealise.Engine.GameAssemblies;
using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.OpenGL;
using Borealise.Engine.Graphics.Vulkan;
using Borealise.Engine.Platform;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Build;

public sealed record GameCodeResult(GameCode? Code, IReadOnlyList<BuildDiagnostic> Diagnostics)
{
    public bool Succeeded => !Diagnostics.HasErrors();
}

/// <summary>Loads a project's C# game code for development runs and validation: compiles when stale, loads, registers.</summary>
public static class DevelopmentScripts
{
    /// <summary>Debug build into <c>Library/ScriptAssemblies</c> (skipped when up to date), then <see cref="LoadAndRegister"/>.</summary>
    /// <param name="onCompile">Called before an actual compile, e.g. to log progress.</param>
    public static async Task<GameCodeResult> LoadAsync(GameProject project, ComponentRegistry registry, Action<string>? onCompile = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ScriptProject? scripts;
        try
        {
            scripts = ScriptProject.For(project);
        }
        catch (FileNotFoundException ex)
        {
            return new GameCodeResult(null, [BuildDiagnostic.Error("BRLB301", ex.Message, project.ProjectFile)]);
        }

        if (scripts is null)
        {
            return new GameCodeResult(null, []);
        }

        var diagnostics = new List<BuildDiagnostic>();
        if (!scripts.IsBuildUpToDate())
        {
            onCompile?.Invoke(scripts.ProjectFile);
            var build = await ScriptCompiler.BuildAsync(scripts, cancellationToken).ConfigureAwait(false);
            diagnostics.AddRange(build.Diagnostics.Select(BuildDiagnostic.FromScript));
            if (!build.Succeeded)
            {
                return new GameCodeResult(null, diagnostics);
            }
        }

        var code = LoadAndRegister(scripts.AssemblyPath, registry, diagnostics);
        return new GameCodeResult(code, diagnostics);
    }

    /// <summary>Loads compiled game code into a collectible context and registers its components; null (with errors) on failure.</summary>
    public static GameCode? LoadAndRegister(string assemblyPath, ComponentRegistry registry, List<BuildDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        var load = new GameAssemblyHost().Load(assemblyPath);
        diagnostics.AddRange(load.Diagnostics.Select(BuildDiagnostic.FromScript));
        if (load.Code is null)
        {
            return null;
        }

        diagnostics.AddRange(GameAssemblyHost.Register(registry, null, load.Code).Select(BuildDiagnostic.FromScript));
        return load.Code;
    }

    /// <summary>Removes game components from <paramref name="registry"/> and unloads the code.</summary>
    public static void Unload(GameCode code, ComponentRegistry registry)
    {
        GameAssemblyHost.Register(registry, code, null);
        GameAssemblyHost.Unload(code);
    }
}

/// <summary>Plays a project from its sources (<c>brls run</c>, Borealise.Engine.Player): compiles stale C# scripts, then runs it.</summary>
public static partial class DevelopmentRun
{
    /// <returns>The <see cref="GameApplication.Run"/> exit code.</returns>
    public static int Run(string[] args, ILoggerFactory loggerFactory, GraphicsDeviceFactory createDevice, Audio.AudioDeviceFactory? createAudio = null, DevelopmentTools? tools = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        LoadNativeLibraries();
        var logger = loggerFactory.CreateLogger("Player");
        if (args.Contains("--wait-for-debugger"))
        {
            LogWaiting(logger, Environment.ProcessId);
            while (!System.Diagnostics.Debugger.IsAttached)
            {
                Thread.Sleep(100);
            }

            args = [.. args.Where(a => a != "--wait-for-debugger")];
        }

        var openGL = VulkanSupport.PrefersOpenGL(logger) && GameWindow.SupportsOpenGL(); // as an exported game does
        IGraphicsDevice Device(IGameWindow window, ILogger log)
        {
            var device = window is GameWindow { GLContext: { } context } ? OpenGLGraphicsDevice.Create(context, window.FramebufferWidth, window.FramebufferHeight) : createDevice(window, log);
            if (device.IsSoftware)
            {
                LogSoftware(logger, device.Description);
            }

            return device;
        }

        return GameApplication.RunAsync(args, Device, loggerFactory, EngineModuleSet.All(createAudio, logger), (project, registry) =>
        {
            var models = ContentCompiler.ImportModels(project);
            var result = DevelopmentScripts.LoadAsync(project, registry, file => LogCompiling(logger, file)).GetAwaiter().GetResult();
            foreach (var diagnostic in models.Concat(result.Diagnostics))
            {
                LogDiagnostic(logger, diagnostic.Severity == BuildSeverity.Error ? LogLevel.Error : LogLevel.Warning, diagnostic);
            }

            return result.Succeeded;
        }, tools: tools, importers: EngineImporters.All(), createWindow: openGL ? options => new GameWindow(options with { OpenGL = true }) : null).GetAwaiter().GetResult(); // a desktop window runs its loop inside, so this completes synchronously
    }

    /// <summary>
    /// Loads the window, sound and shader libraries from where .NET keeps them (<c>runtimes/linux-x64/native</c>). Their bindings
    /// look only beside the program and in the system, and so found none in an installed engine on Linux; a library that is
    /// loaded already is found by its name. Exported games and the editor do the same with their own folders.
    /// </summary>
    private static void LoadNativeLibraries()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var folders = (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (var file in folders.Where(Directory.Exists).SelectMany(Directory.EnumerateFiles).Where(f => Path.GetFileName(f) is "libglfw.so.3" or "libopenal.so" or "libshaderc_shared.so"))
        {
            NativeLibrary.TryLoad(file, out _); // one that does not load is reported by what needs it
        }
    }

    [LoggerMessage(EventId = 6003, Level = LogLevel.Information, Message = "Waiting for a debugger: attach it to process {Process}. Ctrl+C gives up")]
    private static partial void LogWaiting(ILogger logger, int process);

    [LoggerMessage(EventId = 6000, Level = LogLevel.Information, Message = "Compiling scripts {Project}...")]
    private static partial void LogCompiling(ILogger logger, string project);

    [LoggerMessage(EventId = 6002, Level = LogLevel.Warning, Message = "No graphics card is used, the processor draws and the game will be slow. Install or update the graphics driver. ({Device})")]
    private static partial void LogSoftware(ILogger logger, string device);

    [LoggerMessage(EventId = 6001, Message = "{Diagnostic}")]
    private static partial void LogDiagnostic(ILogger logger, LogLevel level, BuildDiagnostic diagnostic);
}
