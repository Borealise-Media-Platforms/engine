// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

namespace Borealise.Engine.Audio.Voice.Tests;

/// <summary>Music streaming: stereo Opus round trips and what a damaged or lost packet becomes.</summary>
public sealed class MusicTests
{
    private static short[] Stereo(int frame) =>
        [.. Enumerable.Range(0, MusicFormat.FrameSamples).Select(i =>
        {
            var t = ((frame * MusicFormat.FrameLength) + (i / 2)) / (float)MusicFormat.SampleRate;
            return (short)(10000 * MathF.Sin(2 * MathF.PI * (i % 2 == 0 ? 440 : 660) * t)); // a different note per side
        })];

    [Fact]
    public void Music_SurvivesOpus_InStereo()
    {
        using var encoder = new MusicEncoder();
        using var decoder = new MusicDecoder();
        var packet = new byte[MusicFormat.MaxPacketBytes];
        var output = new short[MusicFormat.FrameSamples];
        var bytes = 0;
        for (var f = 0; f < 50; f++) // a second: the codec settles in
        {
            var length = encoder.Encode(Stereo(f), packet);
            bytes += length;
            Assert.True(decoder.Decode(packet.AsSpan(0, length), output));
        }

        Assert.InRange(bytes * 8, 64000, 200000); // about the 128 kbps asked for
        double left = 0, right = 0;
        for (var i = 0; i < output.Length; i += 2)
        {
            (left, right) = (left + Math.Abs(output[i]), right + Math.Abs(output[i + 1]));
        }

        Assert.InRange(left / MusicFormat.FrameLength, 5000, 8000); // a 10000 sine averages ~6366: both sides came through
        Assert.InRange(right / MusicFormat.FrameLength, 5000, 8000);
    }

    [Fact]
    public void ADamagedOrMissingPacket_BecomesAConcealedFrame()
    {
        using var decoder = new MusicDecoder();
        var output = new short[MusicFormat.FrameSamples];
        Assert.False(decoder.Decode(new byte[MusicFormat.MaxPacketBytes + 1], output));
        Assert.False(decoder.Decode([], output));
        decoder.Conceal(output); // before anything came: silence, no throw
        Assert.All(output, s => Assert.Equal(0, s));
    }
}
