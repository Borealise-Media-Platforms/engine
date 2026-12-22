// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

namespace Borealise.Engine.Platform;

/// <summary>
/// One frame of a game: the clock, the fixed steps, the update and the render. A window's loop calls <see cref="Run"/>
/// once per frame with the time it measured: a desktop window from its own blocking loop, a browser from
/// <c>requestAnimationFrame</c>. Input for the frame is already in <see cref="IGameWindow.Input"/>.
/// </summary>
public sealed class GameFrames(IGameWindow window, IGameLoop game)
{
    private double? _last;

    /// <summary>Runs one frame at <paramref name="nowSeconds"/> (any monotonic clock); false when it was not rendered (the window has no area, or is not <paramref name="visible"/>: minimized).</summary>
    public bool Run(double nowSeconds, bool visible = true)
    {
        var elapsed = _last is { } last ? nowSeconds - last : 0d;
        _last = nowSeconds;
        var time = window.Clock.Advance(elapsed);
        var steps = window.FixedStep.Accumulate(time.DeltaTime);
        for (var i = 0; i < steps; i++)
        {
            game.FixedUpdate(window.FixedStep.StepSeconds);
        }

        game.Update(time);
        if (!visible || window.FramebufferWidth == 0 || window.FramebufferHeight == 0)
        {
            return false;
        }

        game.Render(time, window.FixedStep.Alpha);
        return true;
    }
}
