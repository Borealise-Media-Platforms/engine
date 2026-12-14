// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

namespace Borealise.Engine.WatchTogether;

/// <summary>What the room made of a command.</summary>
public enum WatchResult
{
    /// <summary>Stale revision, no permission, or a value out of range: nothing changed.</summary>
    Refused,

    /// <summary>Applied; <see cref="WatchSession.State"/> is a new revision.</summary>
    Applied,

    /// <summary>The session is over (skipped or stopped): the room clears it and moves on.</summary>
    Ended,
}

/// <summary>
/// A watch session on the room's side: the authority over what plays. It keeps the one published <see cref="State"/>,
/// validates every command (permission, revision, range) and hands the result to the room to broadcast. Pure: the room
/// feeds it the time.
/// </summary>
public sealed class WatchSession
{
    /// <summary>The rate range a room accepts (1 = as recorded).</summary>
    public const float MinRate = 0.25f, MaxRate = 4f;

    public WatchSession(WatchMedia media, Guid host, Guid owner, WatchControlPolicy policy, long nowMs)
    {
        ArgumentNullException.ThrowIfNull(media);
        (Policy, State) = (policy, new WatchState(media, 0, Playing: true, Rate: 1f, Revision: 1, Host: host, Owner: owner, ServerTimeMs: nowMs));
    }

    public WatchControlPolicy Policy { get; }

    /// <summary>The published state; every applied command replaces it with the next revision.</summary>
    public WatchState State { get; private set; }

    /// <summary>Where the session is at <paramref name="nowMs"/>; the media's length ends it (the room skips it).</summary>
    public long PositionAt(long nowMs) => State.Playing
        ? State.PositionMs + (long)((nowMs - State.ServerTimeMs) * State.Rate)
        : State.PositionMs;

    /// <summary>Whether <paramref name="actor"/> may control the session: the host, a moderator, and the owner by policy.</summary>
    public bool MayControl(Guid actor, bool moderator) =>
        actor == State.Host || moderator || (Policy == WatchControlPolicy.HostAndOwner && actor == State.Owner);

    /// <summary>
    /// Applies a command from <paramref name="actor"/> when it carries the current <paramref name="revision"/> and the
    /// actor may control the session; a stale command loses to the one already applied.
    /// </summary>
    public WatchResult Apply(Guid actor, WatchCommand command, uint revision, long nowMs, bool actorIsModerator)
    {
        if (revision != State.Revision || !MayControl(actor, actorIsModerator))
        {
            return WatchResult.Refused;
        }

        var at = PositionAt(nowMs);
        switch (command.Kind)
        {
            case WatchCommandKind.Play:
                State = State with { PositionMs = at, Playing = true, ServerTimeMs = nowMs };
                break;
            case WatchCommandKind.Pause:
                State = State with { PositionMs = at, Playing = false, ServerTimeMs = nowMs };
                break;
            case WatchCommandKind.Seek:
                State = State with { PositionMs = Clamp(command.PositionMs), ServerTimeMs = nowMs };
                break;
            case WatchCommandKind.Rate:
                if (command.Rate is < MinRate or > MaxRate || !float.IsFinite(command.Rate))
                {
                    return WatchResult.Refused;
                }

                State = State with { PositionMs = at, Rate = command.Rate, ServerTimeMs = nowMs };
                break;
            case WatchCommandKind.Skip or WatchCommandKind.Stop:
                return WatchResult.Ended;
            default:
                return WatchResult.Refused;
        }

        State = State with { Revision = State.Revision + 1 };
        return WatchResult.Applied;
    }

    /// <summary>
    /// The current owner left: the session goes on under the host, so the room never gets stuck waiting for someone who
    /// is gone (the media plays on; its permissions pass to the host).
    /// </summary>
    public void OwnerLeft(Guid owner, long nowMs)
    {
        if (State.Owner == owner)
        {
            State = State with { Owner = State.Host, PositionMs = PositionAt(nowMs), ServerTimeMs = nowMs, Revision = State.Revision + 1 };
        }
    }

    /// <summary>The media's length, once a player's decoder read it: the room then knows when it plays out.</summary>
    public void SetDuration(long durationMs)
    {
        if (durationMs > 0 && State.Media.DurationMs != durationMs)
        {
            State = State with { Media = State.Media with { DurationMs = durationMs } };
        }
    }

    /// <summary>Plays another media in the same session (the queue's next item), keeping whoever may control it.</summary>
    public void Replace(WatchMedia media, Guid host, Guid owner, long nowMs)
    {
        ArgumentNullException.ThrowIfNull(media);
        State = new WatchState(media, 0, Playing: true, State.Rate, State.Revision + 1, host, owner, nowMs);
    }

    private long Clamp(long positionMs)
    {
        var duration = State.Media.DurationMs;
        return Math.Clamp(positionMs, 0, duration > 0 ? duration : long.MaxValue);
    }
}
