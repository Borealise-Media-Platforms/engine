// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-24.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Silk.NET.Assimp;
using Silk.NET.Core.Contexts;

namespace Borealise.Engine.Assets.Models;

/// <summary>
/// Loads Assimp in the version its bindings are written for. The Linux package holds two, and the bindings ask for the
/// older one first there: its structures differ, which loses animations and crashes on embedded textures. They also look
/// for it by themselves, which misses the folders of an installed engine; .NET knows them.
/// </summary>
public static class AssimpLibrary
{
    private const string Linux = "libassimp.so.6";

    public static Assimp GetApi() =>
        OperatingSystem.IsLinux() && Load() is { } library ? new Assimp(new Exports(library)) : Assimp.GetApi();

    private static nint? Load()
    {
        string[] places = [Linux, Path.Combine(AppContext.BaseDirectory, "Dependencies", "Native", Linux), Path.Combine(AppContext.BaseDirectory, "runtimes", "linux-x64", "native", Linux)];
        foreach (var place in places)
        {
            if (NativeLibrary.TryLoad(place, typeof(AssimpLibrary).Assembly, null, out var library))
            {
                return library;
            }
        }

        return null;
    }

    /// <summary>The library's functions by name; it stays loaded for as long as the program runs.</summary>
    private sealed class Exports(nint library) : INativeContext
    {
        public nint GetProcAddress(string proc, int? slot = null) => NativeLibrary.GetExport(library, proc);

        public bool TryGetProcAddress(string proc, [NotNullWhen(true)] out nint addr, int? slot = null) => NativeLibrary.TryGetExport(library, proc, out addr);

        public void Dispose()
        {
        }
    }
}
