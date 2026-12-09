// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-28.

namespace Borealise.Engine.GameHost;

/// <summary>Development builds have no game code; an export compiles the game's list instead (AotBootstrap).</summary>
internal static class GameComponents
{
    public static void Register(Scenes.ComponentRegistry registry) => _ = registry;

    public static bool RegisterDlc(Scenes.ComponentRegistry registry, string dlc) => false;
}
