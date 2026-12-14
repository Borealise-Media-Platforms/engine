// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

using FFmpeg.AutoGen;

namespace Borealise.Engine.WatchTogether.FFmpeg;

/// <summary>
/// The media's sound: decoded with the same demuxer and resampled to one format the mixer takes (48 kHz, stereo,
/// 16-bit). A short queue keeps the decoder from running ahead of the picture; the game drains it every frame.
/// </summary>
public sealed unsafe partial class FfmpegSession : IMediaAudio
{
    /// <summary>How much decoded sound waits at most: more would let the sound run ahead of the video.</summary>
    private const int PcmCapacity = 48_000 * 2 * 3 / 10; // 0.3 s of stereo

    private readonly Lock _pcmGate = new();
    private readonly short[] _pcm = new short[PcmCapacity];
    private int _pcmStart, _pcmLength;
    private readonly byte[] _convert = new byte[1 << 16];
    private AVCodecContext* _audioCodec;
    private SwrContext* _swr;
    private int _audioIndex = -1;

    public int Channels => 2;

    public int SampleRate => 48_000;

    public int Available
    {
        get
        {
            lock (_pcmGate)
            {
                return _pcmLength;
            }
        }
    }

    /// <summary>Copies out queued sound (whole stereo frames); 0 when there is none yet.</summary>
    public int ReadPcm(Span<short> samples)
    {
        lock (_pcmGate)
        {
            var count = Math.Min(samples.Length, _pcmLength) / Channels * Channels;
            if (count <= 0)
            {
                return 0;
            }

            var first = Math.Min(count, _pcm.Length - _pcmStart);
            _pcm.AsSpan(_pcmStart, first).CopyTo(samples);
            _pcm.AsSpan(0, count - first).CopyTo(samples[first..]);
            _pcmStart = (_pcmStart + count) % _pcm.Length;
            _pcmLength -= count;
            return count;
        }
    }

    /// <summary>The media has a sound track the room can hear.</summary>
    public bool HasAudio => _audioIndex >= 0;

    /// <summary>Opens the media's sound stream; -1 when it has none (the picture plays silently).</summary>
    private int OpenAudio(AVFormatContext* format)
    {
        var index = ffmpeg.av_find_best_stream(format, AVMediaType.AVMEDIA_TYPE_AUDIO, -1, -1, null, 0);
        if (index < 0)
        {
            return -1;
        }

        var stream = format->streams[index];
        var decoder = ffmpeg.avcodec_find_decoder(stream->codecpar->codec_id);
        if (decoder is null)
        {
            return -1;
        }

        var codec = ffmpeg.avcodec_alloc_context3(decoder);
        if (codec is null)
        {
            return -1;
        }

        if (ffmpeg.avcodec_parameters_to_context(codec, stream->codecpar) < 0 || ffmpeg.avcodec_open2(codec, decoder, null) < 0)
        {
            ffmpeg.avcodec_free_context(&codec);
            return -1;
        }

        AVChannelLayout stereo = default;
        ffmpeg.av_channel_layout_default(&stereo, Channels);
        SwrContext* swr = null;
        var problem = ffmpeg.swr_alloc_set_opts2(&swr, &stereo, AVSampleFormat.AV_SAMPLE_FMT_S16, SampleRate,
            &codec->ch_layout, codec->sample_fmt, codec->sample_rate, 0, null);
        if (problem < 0 || swr is null || ffmpeg.swr_init(swr) < 0)
        {
            if (swr is not null)
            {
                ffmpeg.swr_free(&swr);
            }

            ffmpeg.avcodec_free_context(&codec);
            return -1;
        }

        _audioCodec = codec;
        _swr = swr;
        _audioIndex = index;
        return index;
    }

    /// <summary>Takes an audio packet's decoded frames and queues them as PCM; blocks, briefly, when the queue is full.</summary>
    private void TakeAudio(AVFrame* frame)
    {
        fixed (byte* target = _convert)
        {
            var outPlanes = new byte*[1];
            outPlanes[0] = target;
            var inPlanes = new byte*[8];
            for (uint i = 0; i < 8; i++)
            {
                inPlanes[i] = frame->extended_data[i];
            }

            int converted;
            fixed (byte** outPointers = outPlanes)
            fixed (byte** inPointers = inPlanes)
            {
                converted = ffmpeg.swr_convert(_swr, outPointers, _convert.Length / (Channels * 2), inPointers, frame->nb_samples);
            }

            if (converted <= 0)
            {
                return;
            }

            Push(_convert.AsSpan(0, converted * Channels * 2));
        }
    }

    /// <summary>Queues PCM for the game thread; when it is full the oldest is dropped, so the sound stays with the picture.</summary>
    private void Push(ReadOnlySpan<byte> bytes)
    {
        var samples = bytes.Length / 2;
        var shorts = new short[samples];
        for (var i = 0; i < samples; i++)
        {
            shorts[i] = (short)(bytes[2 * i] | (bytes[(2 * i) + 1] << 8));
        }

        // A full queue waits for the game (the sound is at its real pace); a reader that never drains would stall the
        // decoder, so after about two seconds the oldest is dropped instead.
        var waited = 0;
        var written = 0;
        while (written < samples && !_stop)
        {
            lock (_pcmGate)
            {
                if (_pcm.Length - _pcmLength < Channels && waited++ > 400)
                {
                    _pcmStart = (_pcmStart + Channels) % _pcm.Length;
                    _pcmLength -= Channels;
                }

                if (_pcm.Length - _pcmLength >= Channels)
                {
                    var count = Math.Min(_pcm.Length - _pcmLength, samples - written) / Channels * Channels;
                    var end = (_pcmStart + _pcmLength) % _pcm.Length;
                    var first = Math.Min(count, _pcm.Length - end);
                    shorts.AsSpan(written, first).CopyTo(_pcm.AsSpan(end));
                    shorts.AsSpan(written + first, count - first).CopyTo(_pcm);
                    _pcmLength += count;
                    written += count;
                    continue;
                }
            }

            Thread.Sleep(5);
        }
    }

    /// <summary>Forgets queued sound (a seek, a pause): it belongs to another position.</summary>
    private void DropAudio()
    {
        lock (_pcmGate)
        {
            (_pcmStart, _pcmLength) = (0, 0);
        }
    }

    private void CloseAudio()
    {
        var swr = _swr;
        if (swr is not null)
        {
            ffmpeg.swr_free(&swr); // a field of a class cannot be addressed; the local can
        }

        var codec = _audioCodec;
        if (codec is not null)
        {
            ffmpeg.avcodec_free_context(&codec);
        }

        _swr = null;
        _audioCodec = null;
        _audioIndex = -1;
    }
}
