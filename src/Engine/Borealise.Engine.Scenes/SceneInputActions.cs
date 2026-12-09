// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Borealise.Engine.InputActions;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine;

/// <summary>
/// Builds the game's <see cref="InputManager"/> once per run (a host hands the same one to every scene, as it does the
/// <see cref="InputState"/>): sources are discovered in the assemblies loaded now that reference Borealise.Engine.Input (the
/// engine's keyboard and mouse, the game's own), and what was found or left out is logged once.
/// </summary>
public static partial class SceneInputActions
{
    /// <summary>True when <paramref name="assembly"/> may hold input processors: it references the input assembly.</summary>
    private static bool References(Assembly assembly, string? name)
    {
        try
        {
            return assembly.GetReferencedAssemblies().Any(r => r.Name == name);
        }
        catch (PlatformNotSupportedException)
        {
            return true; // NativeAOT keeps no reference lists: scan it, the marked types decide
        }
    }

    [RequiresUnreferencedCode("Discovers input processors by reflection.")]
    public static InputManager Create(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        var input = typeof(InputManager).Assembly;
        var name = input.GetName().Name;
        var assemblies = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a == input || (!a.IsDynamic && References(a, name)));
        var manager = new InputManager(InputProcessorRegistry.Discover(assemblies));
        if (logger.IsEnabled(LogLevel.Information))
        {
            var sources = string.Join(", ", manager.Processors.Select(p => $"{p.Id} ({p.Priority})"));
            LogSources(logger, sources);
        }

        foreach (var problem in manager.Problems)
        {
            if (problem.Critical)
            {
                LogCritical(logger, problem.Source, problem.Message);
            }
            else
            {
                LogProblem(logger, problem.Source, problem.Message);
            }
        }

        manager.MethodChanged += method => LogMethod(logger, method);
        manager.Contexts.Changed += () =>
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                var contexts = string.Join(", ", manager.Contexts.Active.Select(c => c.Name));
                LogContexts(logger, contexts);
            }
        };
        return manager;
    }

    [LoggerMessage(EventId = 1300, Level = LogLevel.Information, Message = "Input sources: {Sources}")]
    private static partial void LogSources(ILogger logger, string sources);

    [LoggerMessage(EventId = 1301, Level = LogLevel.Warning, Message = "Input source {Source}: {Message}")]
    private static partial void LogProblem(ILogger logger, string source, string message);

    [LoggerMessage(EventId = 1302, Level = LogLevel.Critical, Message = "Required input source {Source}: {Message}")]
    private static partial void LogCritical(ILogger logger, string source, string message);

    [LoggerMessage(EventId = 1303, Level = LogLevel.Debug, Message = "Input method: {Method}")]
    private static partial void LogMethod(ILogger logger, string method);

    [LoggerMessage(EventId = 1304, Level = LogLevel.Debug, Message = "Input contexts: {Contexts}")]
    private static partial void LogContexts(ILogger logger, string contexts);
}
