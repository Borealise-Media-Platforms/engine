// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Runtime.CompilerServices;
using Borealise.Engine.Core.Logging;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.GameHost;

// Exported game: runs the content packages listed in <Game>_Data/package.json next to the executable.
// Usage: <Game>.exe [--frames N] [--screenshot out.png] [--gpu-validation] [--no-crash-reporter]
internal static class Program
{
    private static int Main(string[] args)
    {
        if (OperatingSystem.IsLinux())
        {
            LinuxHost.Prepare();
        }

        HostLayout.Install();
        return Crashes.Handle(args) ?? Game.Run(args);
    }
}

internal static class Crashes
{
    /// <summary>
    /// The first process starts BRLSCrashHandler.exe (next to the executable), which runs the game as its child and
    /// watches it: crashes leave a report in Logs/Crashes next to the executable, with the dump and game.log, and a
    /// crash window. See docs/engine/crash-reporting.md.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)] // loads the crash reporting assembly only after HostLayout is installed
    public static int? Handle(string[] args) =>
        CrashReporting.CrashReporter.Run(args, new CrashReporting.CrashReporterOptions(
            typeof(Program).Assembly.GetName().Name!,
            CrashReporting.CrashReports.GameDirectory,
            Path.Combine(AppContext.BaseDirectory, "Logs", "game.log"))
        {
            Sentry = SentryReporting.Target,
        });
}

internal static class Game
{
    [MethodImpl(MethodImplOptions.NoInlining)] // engine types load only after HostLayout is installed
    public static int Run(string[] args)
    {
        using var hub = new LogHub().AddSink(new ConsoleLogSink());
        using var sentry = SentryReporting.Start(hub); // disposed after the game: it sends what is queued
#if BRLS_DEVTOOLS
        var debugLogs = new InMemoryLoggerProvider(capacity: 5000);
        hub.AddSink(debugLogs);
        var tools = new DevelopmentTools(log => new Borealise.Engine.DebugUI.DebugOverlay(log), debugLogs);
#else
        DevelopmentTools? tools = null; // Release: no debug UI, no diagnostics
#endif
        return GameStartup.RunAsync(args, AppContext.BaseDirectory, hub, tools, window => ((Platform.GameWindow)window).VulkanSurface, notLoaded: HostLayout.NotLoaded)
            .GetAwaiter().GetResult(); // a desktop window runs its loop inside, so this has completed
    }
}
