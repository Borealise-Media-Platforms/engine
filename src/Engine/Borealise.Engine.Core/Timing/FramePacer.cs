// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

namespace Borealise.Engine.Core.Timing;

/// <summary>
/// Holds a loop to a number of frames a second by sleeping before each frame. Frames follow a schedule, not the last
/// frame's end, so a sleep that runs a little over does not slow the average down; a frame late by more than a whole
/// period starts a new schedule instead of a burst of frames catching up.
/// </summary>
/// <param name="now">A monotonic clock in seconds.</param>
/// <param name="sleep">Sleeps about this many seconds; it may return early (the pacer sleeps again) or late.</param>
public sealed class FramePacer(Func<double> now, Action<double> sleep)
{
    private double? _last; // when the last frame was due

    /// <summary>Returns when the next frame is due at <paramref name="framesPerSecond"/>; at once when it is 0 (no limit).</summary>
    public void Wait(int framesPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(framesPerSecond);
        var time = now();
        if (framesPerSecond == 0 || _last is not { } last)
        {
            _last = time;
            return;
        }

        var period = 1.0 / framesPerSecond;
        var due = last + period;
        while (time < due)
        {
            sleep(due - time);
            time = now();
        }

        _last = time - due < period ? due : time;
    }
}
