// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

namespace Borealise.Engine.InputActions;

/// <summary>
/// What a mode of play lets through (gameplay, a menu, a modal). Active contexts are asked from the highest
/// <see cref="Priority"/> down: an action is available once a context lists it (no list: every action) and unavailable
/// once a <see cref="BlocksBelow"/> context does not. With no active context, every action is available.
/// </summary>
public sealed record InputContext(string Name, int Priority, IReadOnlySet<string>? Actions = null, bool BlocksBelow = true)
{
    internal bool? Decides(string action) => Actions is null || Actions.Contains(action) ? true : BlocksBelow ? false : null;
}
