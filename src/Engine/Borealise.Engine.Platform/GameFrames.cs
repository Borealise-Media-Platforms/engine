// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine.Platform;

/// <summary>
/// One frame of a game: the clock, the fixed steps, the update and the render. A window's loop calls <see cref="Run"/>
/// once per frame with the time it measured: a desktop window from its own blocking loop, a browser from
/// <c>requestAnimationFrame</c>. Input for the frame is already in <see cref="IGameWindow.Input"/>.
/// </summary>
public sealed class GameFrames(IGameWindow window, IGameLoop game)
{
    private double? _last;

    /// <summary>The last frame was not drawn because the game is <see cref="IGameLoop.Idle"/>.</summary>
    public bool Rested { get; private set; }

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

        time = time with { BehindStep = 1f - window.FixedStep.Alpha };
        game.Update(time);
        Rested = false;
        if (!visible || window.FramebufferWidth == 0 || window.FramebufferHeight == 0)
        {
            return false;
        }

        if (game.Idle)
        {
            Rested = true;
            return true; // what the window shows is right
        }

        game.Render(time, window.FixedStep.Alpha);
        return true;
    }
}
