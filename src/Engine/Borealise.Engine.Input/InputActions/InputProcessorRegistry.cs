// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Borealise.Engine.InputActions;

/// <summary>
/// Finds the input sources: every concrete <see cref="InputProcessor"/> marked with <see cref="InputProcessorAttribute"/>
/// in the assemblies given (never the whole runtime), once, ordered by priority then full type name. A source is built
/// with its public constructor taking the most parameters the services can all provide (none: the parameterless one),
/// then started (<see cref="InputProcessor.Initialize"/>). A broken source is left out and reported in
/// <see cref="Problems"/>; only a required one's failure is critical. Trimmed or AOT builds may lose the types: they
/// register sources with <see cref="Register"/> instead.
/// </summary>
public sealed class InputProcessorRegistry
{
    private static readonly ConcurrentDictionary<Assembly, Type[]> Marked = new();
    private readonly List<InputProcessor> _processors = [];
    private readonly List<InputProblem> _problems = [];

    /// <summary>The working sources, highest priority first.</summary>
    public IReadOnlyList<InputProcessor> Processors => _processors;

    public IReadOnlyList<InputProblem> Problems => _problems;

    [RequiresUnreferencedCode("Finds processors by reflection; trimmed builds register them with Register.")]
    public static InputProcessorRegistry Discover(IEnumerable<Assembly> assemblies, IServiceProvider? services = null)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        var registry = new InputProcessorRegistry();
        var found = assemblies.Distinct().OrderBy(a => a.FullName, StringComparer.Ordinal)
            .SelectMany(a => Marked.GetOrAdd(a, registry.MarkedTypes))
            .Select(t => (Type: t, Mark: t.GetCustomAttribute<InputProcessorAttribute>()!))
            .OrderByDescending(p => p.Mark.Priority).ThenBy(p => p.Type.FullName, StringComparer.Ordinal);
        foreach (var (type, mark) in found)
        {
            if (!typeof(InputProcessor).IsAssignableFrom(type) || type.IsAbstract || type.ContainsGenericParameters)
            {
                registry._problems.Add(new InputProblem(type.FullName ?? type.Name, "Not a concrete InputProcessor; left out."));
            }
            else if (registry.Create(type, services) is { } processor)
            {
                registry.Register(processor, mark.Id, mark.Priority);
            }
        }

        return registry;
    }

    /// <summary>Adds a source by hand (trimmed builds, tests); starts it like a discovered one.</summary>
    public bool Register(InputProcessor processor, string id, int priority = 0)
    {
        ArgumentNullException.ThrowIfNull(processor);
        ArgumentException.ThrowIfNullOrEmpty(id);
        if (_processors.Any(p => p.Id == id))
        {
            _problems.Add(new InputProblem(id, $"Id taken by another processor; {processor.GetType().FullName} left out."));
            return false;
        }

        (processor.Id, processor.Priority) = (id, priority);
        try
        {
            processor.Initialize();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _problems.Add(new InputProblem(id, $"Failed to start: {ex.Message}", processor.Required));
            processor.Dispose();
            return false;
        }

        var at = _processors.FindIndex(p => p.Priority < priority);
        _processors.Insert(at < 0 ? _processors.Count : at, processor); // equal priorities keep the order they came in
        return true;
    }

    private Type[] MarkedTypes(Assembly assembly)
    {
        Type?[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            _problems.Add(new InputProblem(assembly.GetName().Name ?? "?", $"Some types did not load: {ex.LoaderExceptions.FirstOrDefault()?.Message}"));
            types = ex.Types;
        }

        return [.. types.OfType<Type>().Where(t => t.IsDefined(typeof(InputProcessorAttribute), inherit: false))];
    }

    private InputProcessor? Create(Type type, IServiceProvider? services)
    {
        foreach (var constructor in type.GetConstructors().OrderByDescending(c => c.GetParameters().Length))
        {
            var arguments = constructor.GetParameters().Select(p => services?.GetService(p.ParameterType)).ToArray();
            if (arguments.Any(a => a is null))
            {
                continue;
            }

            try
            {
                return (InputProcessor)constructor.Invoke(arguments);
            }
            catch (TargetInvocationException ex)
            {
                _problems.Add(new InputProblem(type.FullName ?? type.Name, $"Constructor failed: {ex.InnerException?.Message}"));
                return null;
            }
        }

        _problems.Add(new InputProblem(type.FullName ?? type.Name, "No public constructor whose parameters the services provide."));
        return null;
    }
}
