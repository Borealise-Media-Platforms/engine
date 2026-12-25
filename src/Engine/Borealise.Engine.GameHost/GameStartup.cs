// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Reflection;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Assets;
using Borealise.Engine.Core.Logging;
using Borealise.Engine.GameAssemblies;
using Borealise.Engine.Graphics.OpenGL;
using Borealise.Engine.Graphics.Vulkan;
using Borealise.Engine.IO.Packages;
using Borealise.Engine.Platform;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Silk.NET.Core.Contexts;

namespace Borealise.Engine.GameHost;

/// <summary>
/// Starts an exported game the same way in every game host (the desktop executable, the Android app, which compiles
/// this file too): the log file, the signed packages in <c>&lt;Game&gt;_Data</c>, the game's code, then the runtime.
/// </summary>
internal static class GameStartup
{
    /// <param name="baseDirectory">Holds <c>&lt;Game&gt;_Data</c>, <c>Logs</c> and the optional <c>logging.json</c>.</param>
    /// <param name="surfaceOf">The window's Vulkan surface.</param>
    /// <param name="createWindow">The host's window; null opens a desktop window.</param>
    /// <param name="deviceCreated">Told about the Vulkan device once it exists.</param>
    /// <param name="openGL">The host's OpenGL (ES) device, used instead of Vulkan without a Vulkan 1.3 GPU; null when it has none.</param>
    /// <param name="notLoaded">Native libraries the host could not load, for the log.</param>
    /// <returns>The exit code. A desktop window completes it before returning; another window when it stops.</returns>
    public static async Task<int> RunAsync(string[] args, string baseDirectory, LogHub hub, DevelopmentTools? tools, Func<IGameWindow, IVkSurface?> surfaceOf,
        Func<GameWindowOptions, IGameWindow>? createWindow = null, Action<VulkanGraphicsDevice>? deviceCreated = null,
        Func<IGameWindow, Graphics.IGraphicsDevice>? openGL = null, IReadOnlyList<string>? notLoaded = null)
    {
        var host = typeof(GameStartup).Assembly;
        var name = host.GetName().Name!;
        var data = Path.Combine(baseDirectory, GamePackage.DataFolder(name));
        var fileLog = FileLogSink.TryCreate(Path.Combine(baseDirectory, "Logs", "game.log"), out var fileLogError);
        if (fileLog is null && Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) is { Length: > 0 } local)
        {
            fileLog = FileLogSink.TryCreate(Path.Combine(local, name, "Logs", "game.log"), out _); // installed where the player cannot write (/opt)
        }

        if (fileLog is not null)
        {
            hub.AddSink(fileLog);
        }

        using var loggerFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(hub));
        GameLog.Factory = loggerFactory;
        hub.AddSink(GameLog.Recent);
        var logger = loggerFactory.CreateLogger("Game");
        if (fileLogError is not null)
        {
            HostLog.NoLogFile(logger, fileLogError, fileLog?.FullPath ?? "the console only");
        }

        foreach (var library in notLoaded ?? [])
        {
            HostLog.LibraryNotLoaded(logger, library);
        }

        if (OperatingSystem.IsLinux())
        {
            // No crash handler here, and a game started from a file manager has no console to print to.
            AppDomain.CurrentDomain.UnhandledException += (_, e) => HostLog.Crashed(logger, e.ExceptionObject);
        }

        // Optional logging.json next to the executable raises or lowers levels per logger without rebuilding.
        try
        {
            LoggingSettings.Load(Path.Combine(baseDirectory, "logging.json")).ApplyTo(hub);
        }
        catch (Exception ex) when (ex is SerializationException or IOException)
        {
            HostLog.BadLoggingSettings(logger, ex.Message);
        }

        GamePackage package;
        GameContent content;
        try
        {
            // The manifest must carry a valid signature by the key compiled into this executable, and every package
            // must be signed by it and be exactly the one the manifest lists.
            var signer = Metadata(host, GamePackage.VerificationKeyMetadata) is { } spki ? PackageVerificationKey.FromSubjectPublicKeyInfo(Convert.FromHexString(spki))
                : throw new InvalidDataException("The executable has no package verification key; rebuild the game with brls build.");
            var key = Metadata(host, GamePackage.PackageKeyMetadata) is { } embedded ? EmbeddedPackageKey.Decode(embedded)
                : throw new InvalidDataException("The executable has no package key; rebuild the game with brls build.");
            package = GamePackage.Load(data, signer);
            content = package.OpenContent(data, new PackageOpenOptions(new PackageKeyRing(key), [signer], RequireSignature: true));
        }
        catch (Exception ex) when (ex is SerializationException or IOException or InvalidDataException or FormatException or ArgumentException)
        {
            HostLog.BadPackage(logger, ex);
            return 2;
        }

        using (content)
        {
            HostLog.Starting(logger, package.Name, package.Profile, package.EngineVersion, package.ScriptingBackend, package.Target);
            if (createWindow is null && UseOpenGL(package, logger))
            {
                createWindow = options => new GameWindow(options with { OpenGL = true });
            }
            else if (createWindow is not null && openGL is not null && !UseOpenGL(package, logger))
            {
                openGL = null; // the host's window draws with Vulkan
            }

            return await GameApplication.RunAsync(
                args,
                (window, log) =>
                {
                    if (window is GameWindow { GLContext: { } context })
                    {
                        return OpenGLGraphicsDevice.Create(context, window.FramebufferWidth, window.FramebufferHeight);
                    }

                    if (openGL is not null)
                    {
                        return openGL(window);
                    }

                    var device = VulkanGraphicsDevice.Create(surfaceOf(window), window.FramebufferWidth, window.FramebufferHeight, log, VulkanDeviceOptions.ForApplication(package.Name, window.Options.VSync, window.Options.GraphicsValidation) with { PrecompiledShaders = content.TryRead });
                    deviceCreated?.Invoke(device);
                    return device;
                },
                loggerFactory,
                HostModules.Create(loggerFactory.CreateLogger("Audio")),
                (_, registry) => LoadScripts(package, content, registry, logger),
                content,
                tools,
                createWindow: createWindow).ConfigureAwait(true); // a desktop window runs its loop inside, so this completes synchronously
        }
    }

    /// <summary>
    /// A desktop renders with Vulkan on a real GPU; without one (old GPUs, Vulkan below 1.3, only a CPU implementation)
    /// it falls back to OpenGL 3.3 rather than draw on the processor; a phone to OpenGL ES 3.0 rather than not start.
    /// A 3D game stays with Vulkan, on the processor if need be: OpenGL draws 2D only.
    /// BRLS_GRAPHICS=opengl or vulkan overrides the choice.
    /// </summary>
    private static bool UseOpenGL(GamePackage package, ILogger logger)
    {
        var forced = Environment.GetEnvironmentVariable("BRLS_GRAPHICS")?.ToUpperInvariant();
        if (forced is "OPENGL" or "VULKAN")
        {
            HostLog.GraphicsForced(logger, forced);
            return forced == "OPENGL";
        }

        if (package.Modules?.Contains("world.3d") == true || VulkanSupport.HardwareGpu(logger) is not null)
        {
            return false;
        }

        HostLog.OpenGLFallback(logger);
        return true;
    }

    private static string? Metadata(Assembly host, string key) =>
        host.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value is { Length: > 0 } value ? value : null;

    private static bool LoadScripts(GamePackage package, GameContent content, ComponentRegistry registry, ILogger logger)
    {
#if BRLS_AOT
        // Ahead-of-time build: the game's C# (and the code of the DLC the project lists) is compiled into this
        // executable; components are registered from the lists the build generated (GameComponents.g.cs), with no
        // assembly loading and no type scanning. A DLC's components are registered once its package is mounted.
        _ = package;
        GameComponents.Register(registry);
        void LoadDlc(ExtraContentResult dlc)
        {
            if (dlc.Scripts is not null && !GameComponents.RegisterDlc(registry, dlc.Dlc ?? ""))
            {
                HostLog.DlcCodeNotBuiltIn(logger, dlc.Name);
            }
            else if (dlc.Scripts is not null)
            {
                HostLog.DlcCodeLoaded(logger, dlc.Name);
            }
        }
#else
        // Code comes only from trusted mounts: the official packages and DLC signed with the game's key (untrusted
        // mounts never serve Scripts/). DLC assemblies load into the game's context, so they see its types.
        var host = new GameAssemblyHost();
        var ok = true;
        byte[]? Read(string file) => content.TryRead(GamePackage.ScriptsEntryFolder + file);
        if (package.ScriptsInExecutable)
        {
            ok = Report(GameAssemblyHost.RegisterBuiltIn(registry, typeof(GameStartup).Assembly)); // merged into this assembly by the build
        }
        else if (package.ScriptsAssembly is { } scripts)
        {
            var folder = scripts[..(scripts.LastIndexOf('/') + 1)];
            var load = host.Load(scripts[folder.Length..], file => content.TryRead(folder + file));
            ok = Report(load.Diagnostics.Concat(GameAssemblyHost.Register(registry, null, load.Code))) && load.Code is not null;
        }

        void LoadDlc(ExtraContentResult dlc)
        {
            if (dlc.Scripts is not { } file)
            {
                return;
            }

            if (Path.GetFileName(file) != file || !file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                HostLog.DlcCodeRejected(logger, dlc.Name, file);
                return;
            }

            var load = host.Current is null ? host.Load(file, Read) : host.LoadAdditional(file);
            if (Report(load.Diagnostics.Concat(GameAssemblyHost.Register(registry, null, load.Code))) && load.Code is not null)
            {
                HostLog.DlcCodeLoaded(logger, dlc.Name);
            }
        }

        bool Report(IEnumerable<ScriptDiagnostic> diagnostics)
        {
            var success = true;
            foreach (var diagnostic in diagnostics)
            {
                success &= diagnostic.Severity != ScriptDiagnosticSeverity.Error;
                HostLog.Diagnostic(logger, diagnostic.Severity == ScriptDiagnosticSeverity.Error ? LogLevel.Error : LogLevel.Warning, diagnostic);
            }

            return success;
        }
#endif

        // DLC mounted at startup, then DLC mounted later (keys from the game's server): failures are logged and the game runs on.
        foreach (var dlc in content.ExtraContent.Where(r => r.Status == ExtraContentStatus.Mounted))
        {
            LoadDlc(dlc);
        }

        content.ExtraContentMounted += LoadDlc;
#if BRLS_AOT
        return true;
#else
        return ok;
#endif
    }
}

internal static partial class HostLog
{
    [LoggerMessage(EventId = 7000, Level = LogLevel.Information, Message = "{Game} ({Profile}), built with Borealise.Engine {Version}, {Backend}, {Target}")]
    public static partial void Starting(ILogger logger, string game, string profile, string version, string backend, string target);

    [LoggerMessage(EventId = 7001, Level = LogLevel.Critical, Message = "The game content is missing or damaged; reinstall the game")]
    public static partial void BadPackage(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 7002, Level = LogLevel.Warning, Message = "No log file next to the game ({Reason}); the log is in {Path}")]
    public static partial void NoLogFile(ILogger logger, string reason, string path);

    [LoggerMessage(EventId = 7003, Level = LogLevel.Warning, Message = "logging.json ignored: {Reason}")]
    public static partial void BadLoggingSettings(ILogger logger, string reason);

    [LoggerMessage(EventId = 7004, Level = LogLevel.Information, Message = "Code of {Dlc} loaded")]
    public static partial void DlcCodeLoaded(ILogger logger, string dlc);

    [LoggerMessage(EventId = 7005, Level = LogLevel.Error, Message = "{Dlc} has code this build of the game does not contain (ahead-of-time builds compile DLC code in); update the game. Its content is available, its components are not")]
    public static partial void DlcCodeNotBuiltIn(ILogger logger, string dlc);

    [LoggerMessage(EventId = 7006, Level = LogLevel.Error, Message = "{Dlc} names '{File}' as its code, which is not an assembly file name; its code is not loaded")]
    public static partial void DlcCodeRejected(ILogger logger, string dlc, string file);

    [LoggerMessage(EventId = 7007, Level = LogLevel.Information, Message = "Graphics backend set by BRLS_GRAPHICS: {Backend}")]
    public static partial void GraphicsForced(ILogger logger, string backend);

    [LoggerMessage(EventId = 7008, Level = LogLevel.Warning, Message = "No GPU meets the Vulkan 1.3 requirements (or only a CPU implementation does); rendering with OpenGL (3.3, or ES 3.0 on a phone)")]
    public static partial void OpenGLFallback(ILogger logger);

    [LoggerMessage(EventId = 7009, Level = LogLevel.Warning, Message = "Native library not loaded, what needs it stays off: {Library}")]
    public static partial void LibraryNotLoaded(ILogger logger, string library);

    // The exception as text: Sentry's own hook sends it, and a critical entry carrying it would send it again.
    [LoggerMessage(EventId = 7010, Level = LogLevel.Critical, Message = "The game crashed: {Exception}")]
    public static partial void Crashed(ILogger logger, object exception);

    [LoggerMessage(EventId = 7003, Message = "{Diagnostic}")]
    public static partial void Diagnostic(ILogger logger, LogLevel level, object diagnostic);
}
