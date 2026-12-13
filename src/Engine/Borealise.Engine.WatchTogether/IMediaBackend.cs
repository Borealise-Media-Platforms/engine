// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-13.

namespace Borealise.Engine.WatchTogether;

/// <summary>
/// One decoded video frame, ready to upload: RGBA8888 from the top-left, its rows <see cref="Width"/> x 4 bytes. The
/// backend owns the pixels until the call that presented them returns; a surface copies or uploads them there.
/// </summary>
public interface IVideoFrame
{
    int Width { get; }

    int Height { get; }

    /// <summary>Presentation time in the media's timeline: frames are shown by this, not by when they arrived.</summary>
    long TimestampMs { get; }

    ReadOnlySpan<byte> Pixels { get; }
}

/// <summary>An opened media on one platform: its transport (play, pause, seek, rate) and its clock.</summary>
public interface IMediaSession : IDisposable
{
    /// <summary>Where the decoder is, in the media's timeline.</summary>
    long PositionMs { get; }

    bool IsPlaying { get; }

    /// <summary>How long the media is, 0 while unknown.</summary>
    long DurationMs { get; }

    void Play();

    void Pause();

    void Seek(long positionMs);

    /// <summary>Playback rate; the session clamps it to what its decoder supports.</summary>
    float Rate { get; set; }
}

/// <summary>
/// A platform's video playback: FFmpeg on the desktops, MediaCodec on Android, a browser element in the browser. The
/// playback core (state, clock, drift) is the same for all of them; a backend only opens a source and presents frames.
/// </summary>
public interface IMediaBackend
{
    /// <summary>Whether this backend plays <paramref name="media"/> (by its provider and source form).</summary>
    bool CanPlay(WatchMedia media);

    /// <summary>
    /// Opens <paramref name="media"/>; <paramref name="present"/> receives each frame at its presentation time, in order,
    /// from one thread (the surface marshals to the game thread when it must). Null when it cannot be opened.
    /// </summary>
    IMediaSession? Open(WatchMedia media, Action<IVideoFrame> present);
}
