// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

using Borealise.Engine.WatchTogether.FFmpeg;

namespace Borealise.Engine.WatchTogether.FFmpeg.Tests;

public sealed class FfmpegBackendTests : IDisposable
{
    private readonly string _clip = Path.Combine(AppContext.BaseDirectory, "TestAssets", "Clip.mp4");

    public FfmpegBackendTests() =>
        FfmpegMediaBackend.NativePathOverride = Environment.GetEnvironmentVariable("BOREALISE_FFMPEG");

    public void Dispose() => FfmpegMediaBackend.NativePathOverride = null;

    private static bool Available()
    {
        if (FfmpegMediaBackend.EnsureInitialized(out var problem))
        {
            return true;
        }

        Assert.Skip($"FFmpeg is not installed here: {problem}");
        return false;
    }

    [Fact]
    public void WithoutTheLibraries_NothingIsPlayed()
    {
        // Libraries stay loaded once a process has them, so another folder cannot unload this run: the check only holds
        // where they were never found (Assert.Skip above covers a machine that has none at all).
        FfmpegMediaBackend.NativePathOverride = Path.Combine(Path.GetTempPath(), "no-ffmpeg-here");
        if (FfmpegMediaBackend.EnsureInitialized(out var problem))
        {
            return;
        }

        Assert.NotNull(problem);
        Assert.False(new FfmpegMediaBackend().CanPlay(new WatchMedia("https://example.com/a.mp4")));
    }

    [Theory]
    [InlineData("https://example.com/a.mp4", true)]
    [InlineData("https://example.com/live/a.m3u8", true)]
    [InlineData("https://example.com/page.html", false)]
    [InlineData("file:///tmp/a.mp4", false)]
    public void TheBackend_TakesWhatItCanDecode(string source, bool playable)
    {
        if (!playable || !Available())
        {
            Assert.False(new FfmpegMediaBackend().CanPlay(new WatchMedia(source)));
            return;
        }

        Assert.True(new FfmpegMediaBackend().CanPlay(new WatchMedia(source)));
    }

    [Fact]
    public void ItDecodesTheClip_InPresentationOrder()
    {
        if (!Available())
        {
            return;
        }

        var frames = new List<(int Width, int Height, long At)>();
        var backend = new FfmpegMediaBackend();
        using var session = backend.Open(new WatchMedia(_clip, "Clip"), frame =>
        {
            lock (frames)
            {
                frames.Add((frame.Width, frame.Height, frame.TimestampMs));
            }
        });

        Assert.True(session is not null, $"open failed: {backend.LastError}");
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && frames.Count < 5)
        {
            Thread.Sleep(50);
        }

        lock (frames)
        {
            Assert.True(frames.Count >= 5, $"only {frames.Count} frames");
            Assert.All(frames, f => Assert.Equal((64, 36), (f.Width, f.Height)));
            Assert.Equal(frames.OrderBy(f => f.At).Select(f => f.At), frames.Select(f => f.At)); // in presentation order
        }

        Assert.True(session!.DurationMs is >= 1_900 and <= 2_200, $"duration {session.DurationMs}");
        session.Pause();
        Assert.False(session.IsPlaying);
    }

    [Fact]
    public void AnHttpsMedia_Opens()
    {
        if (!Available())
        {
            return;
        }

        var backend = new FfmpegMediaBackend();
        var source = Environment.GetEnvironmentVariable("BRSL_TEST_MEDIA") ?? "https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4";
        using var session = backend.Open(new WatchMedia(source, "Flower"), _ => { });
        Assert.True(session is not null, $"open failed: {backend.LastError}");
        var deadline = DateTime.UtcNow.AddSeconds(20); // it opens on its own thread
        while (DateTime.UtcNow < deadline && session!.DurationMs == 0)
        {
            Thread.Sleep(50);
        }

        Assert.True(session!.DurationMs > 0, $"duration {session.DurationMs}");
    }

    [Fact]
    public void ThePicture_Moves_WhileTheSoundIsDrainedLikeAGame()
    {
        if (!Available())
        {
            return;
        }

        var clip = Path.Combine(AppContext.BaseDirectory, "TestAssets", "ClipWithSound.mp4");
        var backend = new FfmpegMediaBackend();
        var seen = new List<long>();
        using var session = backend.Open(new WatchMedia(clip, "Clip with sound"), frame =>
        {
            lock (seen)
            {
                seen.Add(frame.TimestampMs);
            }
        });
        Assert.True(session is not null, $"open failed: {backend.LastError}");
        var audio = (IMediaAudio)session!;
        var buffer = new short[1024];
        var started = DateTime.UtcNow;
        while ((DateTime.UtcNow - started).TotalSeconds < 2.5)
        {
            _ = audio.ReadPcm(buffer); // a game: 16 ms a frame, draining what the decoder queued
            Thread.Sleep(16);
        }

        lock (seen)
        {
            Assert.True(seen.Count >= 10, $"only {seen.Count} frames in 2.5 s: the picture stalled");
            Assert.True(seen[^1] - seen[0] >= 1_000, $"the frames covered {seen[^1] - seen[0]} ms");
        }
    }

    [Fact]
    public void ItDecodesTheSound_AsTheMixerTakesIt()
    {
        if (!Available())
        {
            return;
        }

        var clip = Path.Combine(AppContext.BaseDirectory, "TestAssets", "ClipWithSound.mp4");
        var backend = new FfmpegMediaBackend();
        using var session = backend.Open(new WatchMedia(clip, "Clip with sound"), _ => { });
        Assert.True(session is not null, $"open failed: {backend.LastError}");
        Assert.True(session is IMediaAudio, "the session should offer the media's sound");
        var audio = (IMediaAudio)session!;
        Assert.Equal((2, 48_000), (audio.Channels, audio.SampleRate));

        var buffer = new short[16_384];
        var total = 0;
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && total < audio.SampleRate) // half a second of sound
        {
            total += audio.ReadPcm(buffer);
            Thread.Sleep(20);
        }

        Assert.True(total >= audio.SampleRate, $"only {total} samples");
        Assert.Contains(buffer, sample => sample != 0); // not silence: the sine is there
    }
}
