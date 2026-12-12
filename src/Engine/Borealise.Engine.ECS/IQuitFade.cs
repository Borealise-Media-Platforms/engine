// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-12.

namespace Borealise.Engine.ECS;

/// <summary>
/// A scene system that takes the audio down before the process quits (<c>Application.QuitAfterFade</c>): the runtime
/// asks the active scene's system to begin, ticks it each frame, and closes the window when it reports silence. A scene
/// without one quits at the end of the frame, as <c>Application.Quit</c> does.
/// </summary>
public interface IQuitFade
{
    /// <summary>Begins the fade over <paramref name="seconds"/> from the current level.</summary>
    void BeginQuitFade(float seconds);

    /// <summary>Advances the fade by a frame; true once it is done (there is nothing left to hear).</summary>
    bool TickQuitFade(float deltaSeconds);
}
