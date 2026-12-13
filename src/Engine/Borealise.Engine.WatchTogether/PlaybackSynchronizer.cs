// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-13.

namespace Borealise.Engine.WatchTogether;

/// <summary>What a client should do about its drift from the room's position.</summary>
public enum DriftAction
{
    /// <summary>Within the thresholds: nothing, or the picture would be nervous.</summary>
    None,

    /// <summary>Play a little faster or slower until the positions meet.</summary>
    AdjustRate,

    /// <summary>Too far: jump to the room's position.</summary>
    Seek,
}

/// <summary>A correction: a rate to play at, or a position to seek to.</summary>
public readonly record struct DriftCorrection(DriftAction Action, float Rate = 1f, long SeekMs = 0);

/// <summary>
/// Keeps a client's playback on the room's clock without constant seeking: a small drift is left alone, a moderate one
/// is closed by playing slightly faster or slower, a large one by a stronger rate, and a severe one by a seek. The
/// thresholds are configurable (network conditions differ) and called from one thread.
/// </summary>
public sealed class PlaybackSynchronizer(float ignoreMs = 150f, float adjustMs = 500f, float seekMs = 2000f, float rateStep = 0.05f)
{
    /// <summary>Drift at or below this is not corrected at all.</summary>
    public float IgnoreMs { get; } = MathF.Max(0f, ignoreMs);

    /// <summary>Up to this drift, a one-step rate change closes it; beyond it, two steps; beyond <see cref="SeekMs"/>, a seek.</summary>
    public float AdjustMs { get; } = MathF.Max(ignoreMs, adjustMs);

    public float SeekMs => MathF.Max(AdjustMs, seekMs);

    /// <summary>How much one step changes the rate (0.05 = five per cent).</summary>
    public float RateStep { get; } = Math.Clamp(rateStep, 0.005f, 0.2f);

    /// <summary>The correction for a client at <paramref name="localMs"/> when the room is at <paramref name="roomMs"/>.</summary>
    public DriftCorrection Correct(long roomMs, long localMs)
    {
        var drift = roomMs - localMs;
        var distance = Math.Abs((double)drift);
        if (distance <= IgnoreMs)
        {
            return default;
        }

        if (distance <= AdjustMs)
        {
            return new(DriftAction.AdjustRate, RateFor(drift, 1));
        }

        return distance <= SeekMs ? new(DriftAction.AdjustRate, RateFor(drift, 2)) : new(DriftAction.Seek, SeekMs: roomMs);
    }

    private float RateFor(long drift, int steps) => 1f + ((drift > 0 ? 1f : -1f) * RateStep * steps);
}
