// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-13.

namespace Borealise.Engine.WatchTogether;

/// <summary>Who besides the room's host and moderators may control a session.</summary>
public enum WatchControlPolicy
{
    /// <summary>The host and the room's moderators only.</summary>
    HostOnly,

    /// <summary>The host, the moderators, and the player whose media is playing.</summary>
    HostAndOwner,
}

/// <summary>What a player asks the room to do with the session.</summary>
public enum WatchCommandKind
{
    Play,
    Pause,
    Seek,
    Skip,
    Stop,
    Rate,
}

/// <summary>One request from a player; the room checks it, applies it, and publishes a new revision.</summary>
/// <param name="PositionMs">Where to seek, for <see cref="WatchCommandKind.Seek"/>.</param>
/// <param name="Rate">The new playback rate, for <see cref="WatchCommandKind.Rate"/>.</param>
public readonly record struct WatchCommand(WatchCommandKind Kind, long PositionMs = 0, float Rate = 1f);

/// <summary>The session as the room publishes it: what plays, where it is, and who controls it.</summary>
/// <param name="PositionMs">Position at <paramref name="ServerTimeMs"/>; while playing it advances by <paramref name="Rate"/>.</param>
/// <param name="Revision">Bumped by every applied command: a command carrying an older one is refused.</param>
/// <param name="Host">The room's host for the session (the room's own permission rules decide who this is).</param>
/// <param name="Owner">The player whose media is playing (the queue's current item).</param>
public sealed record WatchState(WatchMedia Media, long PositionMs, bool Playing, float Rate, uint Revision, Guid Host, Guid Owner, long ServerTimeMs);
