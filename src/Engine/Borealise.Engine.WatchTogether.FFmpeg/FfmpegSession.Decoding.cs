// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

using System.Diagnostics;
using FFmpeg.AutoGen;

namespace Borealise.Engine.WatchTogether.FFmpeg;

public sealed unsafe partial class FfmpegSession
{
    /// <summary>How far ahead of the clock a frame may wait before it is dropped instead of shown (a stall catch-up).</summary>
    private const long DropBehindMs = 1_000;

    private void Run()
    {
        AVFormatContext* format = null;
        AVCodecContext* codec = null;
        AVPacket* packet = null;
        AVFrame* frame = null;
        SwsContext* sws = null;
        byte[] pixels = [];
        try
        {
            var index = Open(ref format, ref codec, out var timeBase, ref packet, ref frame);
            if (index < 0)
            {
                return;
            }

            _opened = true; // the game may drain sound from now on; the first frame follows

            var stream = format->streams[index];
            var paceStart = Stopwatch.GetTimestamp();
            var paceMedia = -1L;
            var seenAny = false;
            while (!_stop)
            {
                if (TakeSeek() is { } seek)
                {
                    if (ffmpeg.av_seek_frame(format, index, ffmpeg.av_rescale_q(seek, ffmpeg.av_make_q(1, 1000), timeBase), ffmpeg.AVSEEK_FLAG_BACKWARD) < 0)
                    {
                        Error = "The media cannot be seeked.";
                    }

                    ffmpeg.avcodec_flush_buffers(codec);
                    if (_audioCodec is not null)
                    {
                        ffmpeg.avcodec_flush_buffers(_audioCodec);
                    }

                    DropAudio();
                    (paceStart, paceMedia) = (Stopwatch.GetTimestamp(), -1);
                    continue;
                }

                if (!_playing)
                {
                    DropAudio(); // what was queued belongs to before the pause
                    WaitWhilePaused();
                    (paceStart, paceMedia) = (Stopwatch.GetTimestamp(), -1); // resumes from where it is, not from the old baseline
                    continue;
                }

                if (ffmpeg.av_read_frame(format, packet) < 0)
                {
                    break; // the end of the media
                }

                if (packet->stream_index == _audioIndex && _audioCodec is not null)
                {
                    if (_rate == 1f && ffmpeg.avcodec_send_packet(_audioCodec, packet) == 0)
                    {
                        while (ffmpeg.avcodec_receive_frame(_audioCodec, frame) == 0)
                        {
                            TakeAudio(frame);
                            ffmpeg.av_frame_unref(frame);
                        }
                    }

                    ffmpeg.av_packet_unref(packet);
                    continue;
                }

                if (packet->stream_index != index)
                {
                    ffmpeg.av_packet_unref(packet);
                    continue;
                }

                if (ffmpeg.avcodec_send_packet(codec, packet) < 0)
                {
                    ffmpeg.av_packet_unref(packet);
                    continue;
                }

                ffmpeg.av_packet_unref(packet);
                while (ffmpeg.avcodec_receive_frame(codec, frame) == 0)
                {
                    var at = frame->best_effort_timestamp >= 0 ? ffmpeg.av_rescale_q(frame->best_effort_timestamp, timeBase, ffmpeg.av_make_q(1, 1000)) : paceMedia;
                    if (paceMedia < 0)
                    {
                        paceMedia = Math.Max(0, at);
                    }

                    // shortcut: a rate change mid-file re-paces from the next frame, not from the moment it changed; a seek resets it
                    var rate = Math.Max(0.1f, _rate);
                    var elapsed = (long)((Stopwatch.GetTimestamp() - paceStart) / (double)Stopwatch.Frequency * 1000 * rate);
                    var behind = elapsed - (at - paceMedia);
                    if (behind < -1)
                    {
                        Paced((int)Math.Min(-behind / rate, 200));
                        elapsed = (long)((Stopwatch.GetTimestamp() - paceStart) / (double)Stopwatch.Frequency * 1000 * rate);
                        behind = elapsed - (at - paceMedia);
                    }

                    if (behind <= DropBehindMs)
                    {
                        pixels = Present(frame, ref sws, pixels, at);
                        seenAny = true;
                        _seenFrame = true;
                    }

                    lock (_gate)
                    {
                        _positionMs = at;
                        _originMs = at;
                        _originTicks = _clock.ElapsedTicks;
                    }

                    ffmpeg.av_frame_unref(frame);
                }

                if (!seenAny && Error is not null)
                {
                    return;
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Error = ex.Message;
        }
        finally
        {
            CloseAudio();
            if (sws is not null)
            {
                ffmpeg.sws_freeContext(sws);
            }

            if (frame is not null)
            {
                ffmpeg.av_frame_free(&frame);
            }

            if (packet is not null)
            {
                ffmpeg.av_packet_free(&packet);
            }

            if (codec is not null)
            {
                ffmpeg.avcodec_free_context(&codec);
            }

            if (format is not null)
            {
                ffmpeg.avformat_close_input(&format);
            }

            _opened = true;
        }
    }

    /// <summary>Opens the source and its video stream; the stream index, or -1 (with <see cref="Error"/> set).</summary>
    private int Open(ref AVFormatContext* format, ref AVCodecContext* codec, out AVRational timeBase, ref AVPacket* packet, ref AVFrame* frame)
    {
        timeBase = default;
        if (!FfmpegMediaBackend.EnsureInitialized(out var problem))
        {
            Error = problem;
            return -1;
        }

        var context = format; // a ref parameter cannot be addressed; the local can
        var opened = ffmpeg.avformat_open_input(&context, _source, null, null);
        format = context;
        if (opened < 0 || ffmpeg.avformat_find_stream_info(context, null) < 0)
        {
            Error = $"The media could not be opened: {StrError(opened < 0 ? opened : -1)}";
            return -1;
        }
        var index = ffmpeg.av_find_best_stream(format, AVMediaType.AVMEDIA_TYPE_VIDEO, -1, -1, null, 0);
        if (index < 0)
        {
            Error = "The media has no video track.";
            return -1;
        }

        var stream = format->streams[index];
        timeBase = stream->time_base;
        var decoder = ffmpeg.avcodec_find_decoder(stream->codecpar->codec_id);
        if (decoder is null)
        {
            Error = "No decoder for the media's video.";
            return -1;
        }

        codec = ffmpeg.avcodec_alloc_context3(decoder);
        if (ffmpeg.avcodec_parameters_to_context(codec, stream->codecpar) < 0 || ffmpeg.avcodec_open2(codec, decoder, null) < 0)
        {
            Error = "The media's video could not be opened.";
            return -1;
        }

        var duration = stream->duration > 0 ? ffmpeg.av_rescale_q(stream->duration, timeBase, ffmpeg.av_make_q(1, 1000))
            : format->duration > 0 ? format->duration / (ffmpeg.AV_TIME_BASE / 1000) // the container's, when the stream has none
            : 0;
        if (duration > 0)
        {
            Interlocked.Exchange(ref _durationMs, duration);
        }

        packet = ffmpeg.av_packet_alloc();
        frame = ffmpeg.av_frame_alloc();
        _width = codec->width;
        _height = codec->height;
        OpenAudio(format); // -1: no sound track, the picture plays silently
        return index;
    }

    /// <summary>Scale the decoded frame to RGBA and hand it over; the buffer is reused for the next one.</summary>
    private byte[] Present(AVFrame* frame, ref SwsContext* sws, byte[] pixels, long at)
    {
        var (width, height) = (frame->width, frame->height);
        var size = width * height * 4;
        if (pixels.Length != size)
        {
            pixels = new byte[size];
            (_width, _height) = (width, height);
        }

        if (sws is null)
        {
            sws = ffmpeg.sws_getContext(width, height, (AVPixelFormat)frame->format, width, height, AVPixelFormat.AV_PIX_FMT_RGBA,
                4 /* SWS_BILINEAR */, null, null, null);
            if (sws is null)
            {
                Error = "The video's colours could not be converted.";
                return pixels;
            }
        }

        var source = new byte*[4];
        var sourceStrides = new int[4];
        for (uint i = 0; i < 4; i++)
        {
            source[i] = frame->data[i];
            sourceStrides[i] = frame->linesize[i];
        }

        fixed (byte* destination = pixels)
        {
            var planes = new byte*[4];
            var strides = new int[4];
            planes[0] = destination;
            strides[0] = width * 4;
            ffmpeg.sws_scale(sws, source, sourceStrides, 0, height, planes, strides);
        }

        _present(new FfmpegFrame(width, height, pixels, at));
        return pixels;
    }

    private static unsafe string StrError(int code)
    {
        var buffer = stackalloc byte[256];
        return ffmpeg.av_strerror(code, buffer, 256) < 0 ? code.ToString(System.Globalization.CultureInfo.InvariantCulture) : System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)buffer) ?? "";
    }

    private long? TakeSeek()
    {
        lock (_gate)
        {
            var seek = _seekTo;
            _seekTo = -1;
            return seek >= 0 ? seek : null;
        }
    }

    private void WaitWhilePaused()
    {
        while (!_playing && !_stop)
        {
            Thread.Sleep(10);
        }
    }

    private void Paced(int milliseconds)
    {
        for (var slept = 0; slept < milliseconds && !_stop && _playing; slept += 10)
        {
            Thread.Sleep(Math.Min(10, milliseconds - slept));
        }
    }
}
