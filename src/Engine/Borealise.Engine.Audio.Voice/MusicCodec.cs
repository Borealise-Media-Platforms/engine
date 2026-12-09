// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Concentus;
using Concentus.Enums;

namespace Borealise.Engine.Audio.Voice;

/// <summary>The music stream format: 48 kHz stereo 16-bit, interleaved, in 20 ms frames.</summary>
public static class MusicFormat
{
    public const int SampleRate = 48000;

    public const int Channels = 2;

    public const int FrameMilliseconds = 20;

    /// <summary>Frames (sample pairs) in one packet's audio (960).</summary>
    public const int FrameLength = SampleRate * FrameMilliseconds / 1000;

    /// <summary>Interleaved samples in one packet's audio (1920).</summary>
    public const int FrameSamples = FrameLength * Channels;

    /// <summary>The largest packet the encoder writes (Opus's own limit); a received packet above it is not a music packet.</summary>
    public const int MaxPacketBytes = 1275;
}

/// <summary>
/// Opus encoding of music for streaming (Concentus, managed): stereo, tuned for music, variable bitrate around
/// <see cref="Bitrate"/>. A server encodes a track once and sends the packets to every listener, like a radio station.
/// No error correction: the stream is expected to travel reliably. One per stream, one thread.
/// </summary>
public sealed class MusicEncoder : IDisposable
{
    private readonly IOpusEncoder _encoder;

    /// <param name="bitrate">Bits per second; 128 kbps is transparent for most listeners.</param>
    public MusicEncoder(int bitrate = 128000)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(bitrate, 32000);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bitrate, 256000);
        _encoder = OpusCodecFactory.CreateEncoder(MusicFormat.SampleRate, MusicFormat.Channels, OpusApplication.OPUS_APPLICATION_AUDIO);
        _encoder.Bitrate = bitrate;
        _encoder.SignalType = OpusSignal.OPUS_SIGNAL_MUSIC;
        Bitrate = bitrate;
    }

    public int Bitrate { get; }

    /// <summary>Encodes one frame of <see cref="MusicFormat.FrameSamples"/> interleaved samples; returns the packet's length.</summary>
    /// <param name="packet">At least <see cref="MusicFormat.MaxPacketBytes"/> bytes.</param>
    public int Encode(ReadOnlySpan<short> frame, Span<byte> packet)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.Length, MusicFormat.FrameSamples);
        ArgumentOutOfRangeException.ThrowIfLessThan(packet.Length, MusicFormat.MaxPacketBytes);
        return _encoder.Encode(frame, MusicFormat.FrameLength, packet, MusicFormat.MaxPacketBytes);
    }

    public void Dispose() => (_encoder as IDisposable)?.Dispose();
}

/// <summary>
/// Opus decoding of a music stream's packets, in order: <see cref="Decode"/> a packet, or <see cref="Conceal"/> a frame
/// that never came. Packets come from the network: a damaged one becomes a concealed frame, not a crash. One per
/// stream, one thread.
/// </summary>
public sealed class MusicDecoder : IDisposable
{
    private readonly IOpusDecoder _decoder = OpusCodecFactory.CreateDecoder(MusicFormat.SampleRate, MusicFormat.Channels);

    /// <summary>Decodes a packet into <paramref name="frame"/> (<see cref="MusicFormat.FrameSamples"/>); false when it is damaged (the frame is concealed instead).</summary>
    public bool Decode(ReadOnlySpan<byte> packet, Span<short> frame)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(frame.Length, MusicFormat.FrameSamples);
        if (packet.IsEmpty || packet.Length > MusicFormat.MaxPacketBytes)
        {
            Conceal(frame);
            return false;
        }

        try
        {
            var length = _decoder.Decode(packet, frame, MusicFormat.FrameLength, false);
            frame[Math.Max(0, length * MusicFormat.Channels)..MusicFormat.FrameSamples].Clear();
            return true;
        }
        catch (Exception ex) when (ex is OpusException or ArgumentException or IndexOutOfRangeException)
        {
            Conceal(frame);
            return false;
        }
    }

    /// <summary>A frame that never came: Opus fills it in from what came before (silence when that fails too).</summary>
    public void Conceal(Span<short> frame)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(frame.Length, MusicFormat.FrameSamples);
        try
        {
            var length = _decoder.Decode([], frame, MusicFormat.FrameLength, false);
            frame[Math.Max(0, length * MusicFormat.Channels)..MusicFormat.FrameSamples].Clear();
        }
        catch (Exception ex) when (ex is OpusException or ArgumentException or IndexOutOfRangeException)
        {
            frame[..MusicFormat.FrameSamples].Clear(); // nothing to conceal from yet
        }
    }

    public void Dispose() => (_decoder as IDisposable)?.Dispose();
}
