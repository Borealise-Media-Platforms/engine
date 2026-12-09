// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Borealise.Engine.UI;

/// <summary>
/// Finds a navigation's screens: every concrete <typeparamref name="TScreen"/> marked with <see cref="UIScreenAttribute"/>
/// in the assemblies given (never the whole runtime), once, ordered by <see cref="UIScreenAttribute.Order"/> then id. A
/// screen is built with its public constructor taking the most parameters the services can all provide (none: the
/// parameterless one) and initialized. A broken screen is left out and reported in <see cref="Problems"/>, never fatal.
/// Trimmed or AOT builds register screens with <see cref="Register"/> instead. Usage: <c>new UIScreenRegistry&lt;MyScreen&gt;().Discover([typeof(MyScreen).Assembly], services)</c>.
/// </summary>
public sealed class UIScreenRegistry<TScreen> : IDisposable
    where TScreen : UIScreen
{
    private static readonly ConcurrentDictionary<Assembly, Type[]> Marked = new();
    private readonly List<TScreen> _screens = [];
    private readonly List<UIScreenProblem> _problems = [];

    /// <summary>The working screens in navigation order.</summary>
    public IReadOnlyList<TScreen> Screens => _screens;

    public IReadOnlyList<UIScreenProblem> Problems => _problems;

    [RequiresUnreferencedCode("Finds screens by reflection; trimmed builds register them with Register.")]
    public UIScreenRegistry<TScreen> Discover(IEnumerable<Assembly> assemblies, IServiceProvider? services = null)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        var registry = this;
        var found = assemblies.Distinct().OrderBy(a => a.FullName, StringComparer.Ordinal)
            .SelectMany(a => Marked.GetOrAdd(a, registry.MarkedTypes))
            .Select(t => (Type: t, Mark: t.GetCustomAttribute<UIScreenAttribute>()!))
            .OrderBy(p => p.Mark.Order).ThenBy(p => p.Mark.Id, StringComparer.Ordinal);
        foreach (var (type, mark) in found)
        {
            if (!typeof(UIScreen).IsAssignableFrom(type) || type.IsAbstract || type.ContainsGenericParameters)
            {
                registry._problems.Add(new UIScreenProblem(type.FullName ?? type.Name, "Not a concrete screen; left out."));
            }
            else if (typeof(TScreen).IsAssignableFrom(type) && registry.Create(type, services) is { } screen) // other screens belong to other navigations
            {
                registry.Register(screen, mark);
            }
        }

        return registry;
    }

    /// <summary>Adds a screen by hand (trimmed builds, tests) and initializes it like a discovered one.</summary>
    public bool Register(TScreen screen, UIScreenAttribute info)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(info);
        if (string.IsNullOrEmpty(info.Id) || _screens.Any(s => s.Id == info.Id))
        {
            _problems.Add(new UIScreenProblem(info.Id, $"Id empty or taken; {screen.GetType().FullName} left out."));
            return false;
        }

        screen.Info = info;
        try
        {
            screen.Initialize();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _problems.Add(new UIScreenProblem(info.Id, $"Failed to initialize: {ex.Message}"));
            screen.Dispose();
            return false;
        }

        var at = _screens.FindIndex(s => s.Info.Order > info.Order);
        _screens.Insert(at < 0 ? _screens.Count : at, screen);
        return true;
    }

    public TScreen? Find(string id) => _screens.FirstOrDefault(s => s.Id == id);

    public void Dispose()
    {
        foreach (var screen in _screens)
        {
            screen.Dispose();
        }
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
            _problems.Add(new UIScreenProblem(assembly.GetName().Name ?? "?", $"Some types did not load: {ex.LoaderExceptions.FirstOrDefault()?.Message}"));
            types = ex.Types;
        }

        return [.. types.OfType<Type>().Where(t => t.IsDefined(typeof(UIScreenAttribute), inherit: false))];
    }

    private TScreen? Create(Type type, IServiceProvider? services)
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
                return (TScreen)constructor.Invoke(arguments);
            }
            catch (TargetInvocationException ex)
            {
                _problems.Add(new UIScreenProblem(type.FullName ?? type.Name, $"Constructor failed: {ex.InnerException?.Message}"));
                return null;
            }
        }

        _problems.Add(new UIScreenProblem(type.FullName ?? type.Name, "No public constructor whose parameters the services provide."));
        return null;
    }
}
