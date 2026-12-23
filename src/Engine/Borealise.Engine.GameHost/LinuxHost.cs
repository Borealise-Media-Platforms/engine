// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Runtime.InteropServices;

namespace Borealise.Engine.GameHost;

/// <summary>
/// What .NET expects of a Linux desktop and not every one has. Uses only the base class library and runs before
/// anything formats text or asks for a folder.
/// </summary>
internal static partial class LinuxHost
{
    public static void Prepare()
    {
#if !BRLS_AOT
        // Without libicu .NET ends the process at the first text it formats. Without cultures the game runs fine.
        if (LoadIcu() == 0)
        {
            AppContext.SetSwitch("System.Globalization.Invariant", true);
            AppContext.SetSwitch("System.Globalization.PredefinedCulturesOnly", false);
        }
#endif

        // A fresh account has no ~/.local/share yet, and .NET answers "" for a folder that is not there: settings and
        // caches would then land in the current directory.
        try
        {
            _ = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // No home to write to: whatever saves there reports it.
        }
    }

#if !BRLS_AOT
    // The call .NET makes itself, which only loads the library; 0 when there is none.
    [LibraryImport("libSystem.Globalization.Native", EntryPoint = "GlobalizationNative_LoadICU")]
    private static partial int LoadIcu();
#endif
}
