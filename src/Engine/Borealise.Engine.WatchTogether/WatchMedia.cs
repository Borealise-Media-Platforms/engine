// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-13.

namespace Borealise.Engine.WatchTogether;

/// <summary>
/// A video watched together: its title, how it is fetched, and how long it is. The room publishes the reference only;
/// every client fetches and decodes it itself, so frames never cross the network.
/// </summary>
/// <param name="Source">An absolute http(s) URL of a media file or an HLS playlist; validated before it reaches a client.</param>
/// <param name="Title">What the room shows for it (already cut to the protocol's limit by the room).</param>
/// <param name="DurationMs">How long it is, 0 when not known yet (a live stream, or metadata not read yet).</param>
/// <param name="Provider">How the source is played (<c>mp4</c>, <c>hls</c>, <c>youtube</c>), for the client's backend choice.</param>
public sealed record WatchMedia(string Source, string Title = "", long DurationMs = 0, string Provider = "")
{
    /// <summary>The longest source the room accepts, in characters.</summary>
    public const int MaxSourceLength = 2048;

    /// <summary>The problem with <paramref name="source"/>, or null when it may be watched together: http(s) only, bounded.</summary>
    public static string? CheckSource(string? source) =>
        source is not { Length: > 0 and <= MaxSourceLength } ? $"Give a media address of up to {MaxSourceLength} characters."
        : !Uri.TryCreate(source, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ? "Only http and https media addresses can be watched."
        : uri.IsLoopback || uri.IsUnc ? "That address is not reachable from the room's players."
        : null;
}
