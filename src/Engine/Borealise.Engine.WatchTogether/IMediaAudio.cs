// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

namespace Borealise.Engine.WatchTogether;

/// <summary>
/// A media's sound, decoded to one fixed format the mixer takes: interleaved 16-bit PCM, <see cref="Channels"/>
/// samples a frame. The decoder fills a short queue; the game drains it into a streaming voice each frame.
/// </summary>
public interface IMediaAudio
{
    int Channels { get; }

    int SampleRate { get; }

    /// <summary>How many samples may be drained now (a multiple of <see cref="Channels"/>).</summary>
    int Available { get; }

    /// <summary>Copies out the queued samples (whole frames); returns how many were copied, 0 when silent for now.</summary>
    int ReadPcm(Span<short> samples);
}
