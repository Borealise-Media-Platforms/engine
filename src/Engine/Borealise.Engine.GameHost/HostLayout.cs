// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace Borealise.Engine.GameHost;

/// <summary>
/// Resolves the exported game's dependencies from <c>Dependencies/Managed</c> and <c>Dependencies/Native</c>. Uses only
/// the base class library: it must run before any engine assembly is needed.
/// </summary>
internal static class HostLayout
{
    public static string ManagedDirectory { get; } = Path.Combine(AppContext.BaseDirectory, Runtime.GamePackage.ManagedFolder); // a const: no engine assembly is loaded

    public static string NativeDirectory { get; } = Path.Combine(AppContext.BaseDirectory, Runtime.GamePackage.NativeFolder);

    public static void Install()
    {
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            var path = Path.Combine(ManagedDirectory, name.Name + ".dll");
            return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        };
        AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, name) =>
        {
            // Windows: name.dll; Linux: libname.so (the packages' names), or the name as given.
            string[] candidates = OperatingSystem.IsWindows()
                ? [name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name : name + ".dll"]
                : [name, name + ".so", "lib" + name + ".so"];
            return candidates.Select(c => Path.Combine(NativeDirectory, c)).FirstOrDefault(File.Exists) is { } path ? NativeLibrary.Load(path) : 0;
        };

        // Some bindings (Silk.NET's GLFW loader) probe fixed paths next to the executable. A library that is already
        // loaded is reused by name, so loading the game's native libraries up front covers every loader.
        if (Directory.Exists(NativeDirectory))
        {
            foreach (var library in Directory.EnumerateFiles(NativeDirectory, OperatingSystem.IsWindows() ? "*.dll" : "*.so*"))
            {
                NativeLibrary.Load(library);
            }
        }
    }
}
