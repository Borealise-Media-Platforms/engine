// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

using System.Diagnostics;
using FFmpeg.AutoGen;

namespace Borealise.Engine.WatchTogether.FFmpeg;

/// <summary>
/// One media opened with FFmpeg, decoded on its own thread and presented frame by frame at the pace of its
/// presentation timestamps (not of arrival): play, pause, seek and rate act on that clock. Video only for now; the same
/// demuxer feeds the audio track next.
/// </summary>
public sealed unsafe partial class FfmpegSession : IMediaSession
{
    private readonly Thread _thread;
    private readonly Lock _gate = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly string _source;
    private readonly Action<IVideoFrame> _present;
    private volatile bool _playing = true;
    private volatile bool _stop;
    private float _rate = 1f;
    private long _seekTo = -1;
    private long _positionMs;
    private long _originMs; // the media position the clock counts from
    private long _originTicks; // the clock when it started counting from it
    private long _durationMs;
    private int _width, _height;
    private volatile bool _opened;
    private volatile bool _seenFrame;

    internal FfmpegSession(string source, Action<IVideoFrame> present)
    {
        (_source, _present) = (source, present);
        _originTicks = _clock.ElapsedTicks; // from here, not from the process's start: nothing has played yet
        _thread = new Thread(Run) { IsBackground = true, Name = "FFmpeg decoder" };
        _thread.Start(); // opening may take a network round trip: never on the game thread
    }

    public long PositionMs
    {
        get
        {
            lock (_gate)
            {
                if (!_seenFrame)
                {
                    return _originMs; // nothing decoded yet: where the media was asked to start, not where a clock drifted
                }

                return _playing ? _originMs + (long)((_clock.ElapsedTicks - _originTicks) / (double)Stopwatch.Frequency * 1000 * _rate) : _positionMs;
            }
        }
    }

    public bool IsPlaying => _playing && !_stop;

    public long DurationMs => Interlocked.Read(ref _durationMs);

    public float Rate
    {
        get => _rate;
        set
        {
            if (value is not (> 0f and <= 8f) || !float.IsFinite(value))
            {
                return;
            }

            lock (_gate)
            {
                _originMs = PositionMsUnlocked();
                _originTicks = _clock.ElapsedTicks;
                _positionMs = _originMs;
                _rate = value;
            }
        }
    }

    public void Play()
    {
        lock (_gate)
        {
            if (!_playing)
            {
                (_originMs, _originTicks, _playing) = (_positionMs, _clock.ElapsedTicks, true);
            }
        }
    }

    public void Pause()
    {
        lock (_gate)
        {
            if (_playing)
            {
                _positionMs = PositionMsUnlocked();
                _playing = false;
            }
        }
    }

    public void Seek(long positionMs)
    {
        lock (_gate)
        {
            _seekTo = Math.Max(0, DurationMs > 0 ? Math.Min(positionMs, DurationMs) : positionMs);
            _positionMs = _seekTo;
            (_originMs, _originTicks) = (_seekTo, _clock.ElapsedTicks);
        }
    }

    /// <summary>The first frame decoded, or null when the media could not be opened (the reason is in <see cref="Error"/>).</summary>
    public bool Opened => _opened && Error is null;

    /// <summary>Why the media could not be played, or null.</summary>
    public string? Error { get; private set; }

    public void Dispose()
    {
        _stop = true;
        _thread.Join(TimeSpan.FromSeconds(2));
    }

    private long PositionMsUnlocked() => _originMs + (long)((_clock.ElapsedTicks - _originTicks) / (double)Stopwatch.Frequency * 1000 * _rate);

}
