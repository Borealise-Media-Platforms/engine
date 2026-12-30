// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics.Vulkan.ShaderCompilation;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Build;
using Borealise.Engine.Graphics.Vulkan;
using Borealise.Engine.Runtime;

// Usage: Borealise.Engine.Player <project> [--frames N] [--screenshot out.png] [--gpu-validation] [--overlay] [--no-diagnostics] [--wait-for-debugger] [--no-crash-reporter]
// Crashes leave a report in %LOCALAPPDATA%/Borealise.Engine/Crashes/Player (docs/engine/crash-reporting.md).
if (Borealise.Engine.CrashReporting.CrashReporter.Run(args, new(
    "Borealise.Engine Player",
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Borealise.Engine", "Crashes", "Player"))) is { } crashHandlerExit)
{
    return crashHandlerExit; // BRLSCrashHandler.exe runs the Player from here on
}

var debugLogs = new Borealise.Engine.Core.Logging.InMemoryLoggerProvider(capacity: 5000);
using var logHub = new Borealise.Engine.Core.Logging.LogHub().AddSink(new Borealise.Engine.Core.Logging.ConsoleLogSink()).AddSink(debugLogs);
using var loggerFactory = LoggerFactory.Create(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(logHub));
Borealise.Engine.GameLog.Factory = loggerFactory;
return DevelopmentRun.Run(
    args,
    loggerFactory,
    (window, log) => VulkanGraphicsDevice.Create(((Borealise.Engine.Platform.GameWindow)window).VulkanSurface, window.FramebufferWidth, window.FramebufferHeight, log, VulkanDeviceOptions.ForApplication("Player", window.Options.VSync, window.Options.GraphicsValidation).WithShaderc()),
    Borealise.Engine.Audio.OpenAL.OpenALAudioDevice.Create,
    new DevelopmentTools(log => new Borealise.Engine.DebugUI.DebugOverlay(log), debugLogs));
