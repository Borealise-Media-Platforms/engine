// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-24.

using Silk.NET.Core.Contexts;
using Silk.NET.Assimp;

namespace Borealise.Engine.Assets.Models;

/// <summary>
/// Loads Assimp in the version its bindings are written for. The Linux package holds two, and the bindings ask for the
/// older one first there: its structures differ, which loses animations and crashes on embedded textures.
/// </summary>
public static class AssimpLibrary
{
    private const string Linux = "libassimp.so.6";

    public static Assimp GetApi()
    {
        if (OperatingSystem.IsLinux())
        {
            try
            {
                return new Assimp(new DefaultNativeContext(Linux));
            }
            catch (FileNotFoundException)
            {
                // a system's own build under another name: what the bindings find
            }
        }

        return Assimp.GetApi();
    }
}
