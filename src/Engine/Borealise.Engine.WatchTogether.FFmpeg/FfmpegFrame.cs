// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

namespace Borealise.Engine.WatchTogether.FFmpeg;

/// <summary>One decoded frame as the surface wants it: RGBA8888, top-down, no padding; the buffer is reused for the next frame.</summary>
public sealed class FfmpegFrame(int width, int height, byte[] pixels, long timestampMs) : IVideoFrame
{
    public int Width => width;

    public int Height => height;

    public long TimestampMs => timestampMs;

    public ReadOnlySpan<byte> Pixels => pixels.AsSpan(0, width * height * 4);
}
