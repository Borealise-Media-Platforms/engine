// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Core.Timing;

/// <summary>Timing snapshot for one frame. All values are seconds.</summary>
/// <param name="DeltaTime">Frame delta after time scale and pause are applied.</param>
/// <param name="UnscaledDeltaTime">Frame delta clamped against hitches, ignoring time scale and pause.</param>
/// <param name="TotalTime">Sum of scaled deltas since the clock started.</param>
/// <param name="UnscaledTotalTime">Sum of unscaled deltas since the clock started.</param>
/// <param name="FrameCount">Number of frames advanced, starting at 1 for the first frame.</param>
public readonly record struct FrameTime(
    float DeltaTime,
    float UnscaledDeltaTime,
    double TotalTime,
    double UnscaledTotalTime,
    long FrameCount)
{
    /// <summary>
    /// How much of a fixed step this frame is behind the last one, from 0 to 1. What moves in fixed steps is shown that far back on its way, so
    /// that it moves evenly on a screen of any speed.
    /// </summary>
    public float BehindStep { get; init; }
}
