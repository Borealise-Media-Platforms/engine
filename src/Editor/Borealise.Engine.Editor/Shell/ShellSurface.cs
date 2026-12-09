// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

namespace Borealise.Engine.Editor.Shell;

/// <summary>What the engine's surface shows under the shell.</summary>
internal enum ShellSurface
{
    /// <summary>The ImGui workspace: Scene and the ImGui editors not yet in the shell.</summary>
    Workspace,

    /// <summary>The Scene view (2D projects), filling the surface.</summary>
    Scene,

    /// <summary>The game's view, filling the surface.</summary>
    Game,
}
