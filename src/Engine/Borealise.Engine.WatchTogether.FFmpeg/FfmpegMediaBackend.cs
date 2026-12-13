// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

using FFmpeg.AutoGen;

namespace Borealise.Engine.WatchTogether.FFmpeg;

/// <summary>
/// The desktop media backend: FFmpeg (LGPL) demuxes and decodes, and this pipeline hands frames to a
/// <see cref="VideoSurface"/>. The native libraries live in <see cref="NativeFolder"/> (shipped beside the game); without
/// them <see cref="CanPlay"/> is false everywhere and nothing tries to open a media.
/// </summary>
public sealed class FfmpegMediaBackend : IMediaBackend
{
    private static readonly string[] Extensions = [".mp4", ".m3u8", ".webm", ".mkv", ".mov", ".m4v", ".ts", ".ogv", ".flv"];
    private static readonly Lock Gate = new();
    private static bool _tried;
    private static string? _problem;
    private static string? _root;

    /// <summary>Where the shipped FFmpeg libraries are, relative to the game's folder.</summary>
    public const string NativeFolder = "Dependencies/Native/FFmpeg";

    /// <summary>Overrides <see cref="NativeFolder"/> (tests, tools).</summary>
    public static string? NativePathOverride { get; set; }

    /// <summary>Loads the libraries once and says what went wrong when they cannot be loaded (null: they work).</summary>
    public static bool EnsureInitialized(out string? problem)
    {
        lock (Gate)
        {
            var root = NativePathOverride ?? Path.Combine(AppContext.BaseDirectory, NativeFolder);
            if (!_tried || _root != root)
            {
                _tried = true;
                _root = root;
                _problem = null;
                try
                {
                    ffmpeg.RootPath = _root;
                    DynamicallyLoadedBindings.Initialize();
                    if (string.IsNullOrEmpty(ffmpeg.av_version_info())) // a real call: loading alone proves nothing
                    {
                        throw new InvalidOperationException("the libraries answered nothing");
                    }
                }
                catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or InvalidOperationException or NotSupportedException)
                {
                    _problem = $"FFmpeg is not available ({ex.GetType().Name}: {ex.Message}). Put its libraries in {_root}.";
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _problem = $"FFmpeg could not be loaded from {_root}: {ex.Message}";
                }
            }

            problem = _problem;
            return problem is null;
        }
    }

    /// <summary>The version FFmpeg reports ("8.1..."), or null when the libraries are not there.</summary>
    public static string? Version => EnsureInitialized(out _) ? ffmpeg.av_version_info() : null;

    /// <summary>Why the last <see cref="Open"/> failed, or null.</summary>
    public string? LastError { get; private set; }

    public bool CanPlay(WatchMedia media)
    {
        ArgumentNullException.ThrowIfNull(media);
        if (!EnsureInitialized(out _))
        {
            return false;
        }

        // a rooted path is for a locally chosen media (tests, tools); the wire refuses it, so a room never sends one
        var path = Path.IsPathRooted(media.Source) ? media.Source
            : Uri.TryCreate(media.Source, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri.AbsolutePath
            : null;
        if (path is null)
        {
            return false;
        }

        return Extensions.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase)) || media.Provider is "hls" or "mp4" or "webm";
    }

    /// <summary>Opens the media; null when it cannot be opened (the session says why in <see cref="FfmpegSession.Error"/>).</summary>
    public IMediaSession? Open(WatchMedia media, Action<IVideoFrame> present)
    {
        ArgumentNullException.ThrowIfNull(media);
        ArgumentNullException.ThrowIfNull(present);
        if (!CanPlay(media))
        {
            return null;
        }

        var session = new FfmpegSession(media.Source, present);
        LastError = session.Error;
        return session.Opened ? session : Dispose(session);
    }

    private static IMediaSession? Dispose(FfmpegSession session)
    {
        session.Dispose();
        return null;
    }

}
