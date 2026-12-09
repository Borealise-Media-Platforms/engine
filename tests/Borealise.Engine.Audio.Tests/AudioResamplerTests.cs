// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using Borealise.Engine.Audio;

namespace Borealise.Engine.Audio.Tests;

public sealed class AudioResamplerTests
{
    private static short[] Tone(float hz, int rate, int frames, int channels = 1) =>
        [.. Enumerable.Range(0, frames * channels).Select(i => (short)(12000 * MathF.Sin(2 * MathF.PI * hz * (i / channels) / rate)))];

    [Fact]
    public void ATone_KeepsItsPitchAndLength_FromCdRateTo48k_InBlocksOfAnySize()
    {
        var resampler = new AudioResampler(2, 44100, 48000);
        var input = Tone(440, 44100, 44100, channels: 2); // one second
        var output = new List<short>();
        for (var at = 0; at < input.Length; at += 2 * 37) // odd block sizes: the state carries across
        {
            resampler.Process(input.AsSpan(at, Math.Min(2 * 37, input.Length - at)), output);
        }

        Assert.InRange(output.Count / 2, 47990, 48000); // a second at 48 kHz, but the last two frames
        var expected = Tone(440, 48000, 48000, channels: 2);
        var error = Enumerable.Range(0, output.Count).Average(i => Math.Abs(output[i] - expected[i]));
        Assert.True(error < 60, $"mean error {error}"); // under 0.5% of the tone's amplitude
    }

    [Fact]
    public void EqualRates_PassThrough()
    {
        var resampler = new AudioResampler(1, 48000, 48000);
        var output = new List<short>();
        resampler.Process([1, 2, 3], output);
        Assert.Equal([1, 2, 3], output);
    }

    [Fact]
    public void PartFrames_AreRefused() =>
        Assert.Throws<ArgumentException>(() => new AudioResampler(2, 44100, 48000).Process([1, 2, 3], []));
}
