// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-02.

namespace Borealise.Engine.Runtime;

/// <summary>
/// The desktop targets' file names: the game's executable (<c>.exe</c> on Windows, none on Linux) and its native
/// libraries. Modules name their libraries as on Windows (<see cref="Modules.ModuleDefinition.NativeLibraries"/>); Linux packages ship the
/// same libraries as <c>lib*.so</c>, as the NuGet packages build them.
/// </summary>
public static class GameTargets
{
    public const string Windows = "win-x64";
    public const string Linux = "linux-x64";

    /// <summary>An APK for arm64 devices and x86_64 emulators (not a .NET runtime identifier: the app has both).</summary>
    public const string Android = "android";

    private static readonly Dictionary<string, string> LinuxNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["glfw3.dll"] = "libglfw.so.3",
        ["soft_oal.dll"] = "libopenal.so",
    };

    public static bool IsWindows(string target) => target is null || target.StartsWith("win", StringComparison.Ordinal);

    /// <summary>The game's executable file for <paramref name="name"/>.</summary>
    public static string Executable(string name, string target) => IsWindows(target) ? name + ".exe" : name;

    /// <summary>A native library's file on <paramref name="target"/>, from its Windows name (<c>vma.dll</c>: <c>libvma.so</c>).</summary>
    public static string NativeLibrary(string windowsName, string target)
    {
        ArgumentNullException.ThrowIfNull(windowsName);
        return IsWindows(target) ? windowsName
            : LinuxNames.TryGetValue(windowsName, out var name) ? name
            : "lib" + Path.GetFileNameWithoutExtension(windowsName) + ".so";
    }
}
