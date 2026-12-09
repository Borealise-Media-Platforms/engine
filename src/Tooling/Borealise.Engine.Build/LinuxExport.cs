// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build;

/// <summary>
/// What a Linux build (<c>linux-x64</c>) cannot have: the browser module (its host is CefSharp, Windows only) and, when
/// building on another system, ahead-of-time scripts (NativeAOT compiles for the system it runs on). The game ships
/// without the crash handler, whose report window is Win32: a crash is written to the console.
/// </summary>
public static class LinuxExport
{
    public static bool IsLinux(BuildProfile profile) => (profile ?? throw new ArgumentNullException(nameof(profile))).Target == GameTargets.Linux;

    /// <summary>MNVB126 (browser module), MNVB127 (AOT built on another system).</summary>
    public static IEnumerable<BuildDiagnostic> Check(BuildProfile profile, ModuleResolution resolution, bool buildingOnLinux)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(resolution);
        if (resolution.Modules.Any(m => m.Id == "browser"))
        {
            yield return BuildDiagnostic.Error("MNVB126", "Module 'browser' is not available in Linux builds: its page host is Windows only. Turn it off in the project's modules, or build for win-x64.");
        }

        if (profile.ScriptingBackend == "aot" && !buildingOnLinux)
        {
            yield return BuildDiagnostic.Error("MNVB127", "Ahead-of-time Linux builds must be made on Linux (NativeAOT does not compile for another system). Use the jit scripting backend, or build on Linux.");
        }
    }
}
