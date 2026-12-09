// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.InputActions;

/// <summary>
/// The player's input settings, saved by the game's own settings: rebound controls and sources turned on or off. An
/// action with no binding here keeps its defaults; <see cref="InputManager.Apply"/> drops what does not fit.
/// </summary>
public sealed class InputConfiguration
{
    public List<InputBinding> Bindings { get; init; } = [];

    /// <summary>Processor id to enabled; a source not listed starts as its <see cref="InputProcessor.EnabledByDefault"/>.</summary>
    public Dictionary<string, bool> Processors { get; init; } = [];
}
