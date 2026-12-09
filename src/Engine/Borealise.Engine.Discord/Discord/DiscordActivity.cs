// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Discord.Sdk;

namespace Borealise.Engine.Discord;

/// <summary>A link button under the activity (at most two); others see it, the player does not.</summary>
public sealed record DiscordButton(string Label, string Url);

/// <summary>
/// What a player's Discord profile shows while the game runs. Image keys name art uploaded to the Discord
/// application (Rich Presence assets) or are https URLs. Discord refuses text shorter than 2 characters, so such text is
/// left out; longer text is cut to Discord's limits.
/// </summary>
/// <param name="Details">The first line (where they are: a room, a level).</param>
/// <param name="State">The second line (what they do there).</param>
/// <param name="Start">Shown as time elapsed since then; with <paramref name="End"/>, as a progress bar.</param>
/// <param name="End">When it ends (a track): with <paramref name="Start"/>, Discord draws a progress bar.</param>
/// <param name="PartySize">With <paramref name="PartyMax"/>: "(3 of 10)" after the state.</param>
/// <param name="PartyId">The party (a room): needed for the size and for joining.</param>
/// <param name="JoinSecret">
/// With a party: Discord offers "Ask to join" and invites, and hands this to the friend's game
/// (<see cref="DiscordClient.JoinRequested"/>). Anyone it reaches may use it, so it names a place, never a credential.
/// Discord then shows no link buttons.
/// </param>
/// <param name="Listening">
/// "Listening to" instead of "Playing" (music, as Spotify shows), with <paramref name="Details"/> (the track) as the
/// status line in member lists instead of the game's name.
/// </param>
public sealed record DiscordActivity(
    string? Details = null,
    string? State = null,
    DateTimeOffset? Start = null,
    string? LargeImage = null,
    string? LargeText = null,
    string? SmallImage = null,
    string? SmallText = null,
    int PartySize = 0,
    int PartyMax = 0,
    string? PartyId = null,
    IReadOnlyList<DiscordButton>? Buttons = null,
    string? JoinSecret = null,
    DateTimeOffset? End = null,
    bool Listening = false)
{
    private const int MaxText = 128;

    /// <summary>The activity as the Discord SDK takes it; the caller disposes it.</summary>
    public Activity ToSdk()
    {
        var activity = new Activity();
        activity.SetType(Listening ? ActivityTypes.Listening : ActivityTypes.Playing);
        if (Listening)
        {
            activity.SetStatusDisplayType(StatusDisplayTypes.Details);
        }

        activity.SetDetails(Text(Details));
        activity.SetState(Text(State));
        if (Start is not null || End is not null)
        {
            using var timestamps = new ActivityTimestamps();
            if (Start is { } start)
            {
                timestamps.SetStart((ulong)Math.Max(0, start.ToUnixTimeMilliseconds()));
            }

            if (End is { } end)
            {
                timestamps.SetEnd((ulong)Math.Max(0, end.ToUnixTimeMilliseconds()));
            }

            activity.SetTimestamps(timestamps);
        }

        using var assets = new ActivityAssets();
        assets.SetLargeImage(Text(LargeImage, 300));
        assets.SetLargeText(Text(LargeText));
        assets.SetSmallImage(Text(SmallImage, 300));
        assets.SetSmallText(Text(SmallText));
        activity.SetAssets(assets);
        if (PartyMax > 0 && Text(PartyId) is { } partyId)
        {
            using var party = new ActivityParty();
            party.SetId(partyId);
            party.SetCurrentSize(Math.Clamp(PartySize, 1, PartyMax));
            party.SetMaxSize(PartyMax);
            party.SetPrivacy(ActivityPartyPrivacy.Public);
            activity.SetParty(party);
            if (Text(JoinSecret) is { } secret)
            {
                using var secrets = new ActivitySecrets();
                secrets.SetJoin(secret);
                activity.SetSecrets(secrets);
                return activity; // Discord shows either the join buttons or link buttons
            }
        }

        foreach (var link in Buttons?.Take(2) ?? [])
        {
            using var button = new ActivityButton();
            button.SetLabel(Cut(link.Label, 32));
            button.SetUrl(Cut(link.Url, 512));
            activity.AddButton(button);
        }

        return activity;
    }

    /// <summary>Text as Discord accepts it: null when shorter than 2 characters, cut to <paramref name="max"/>.</summary>
    internal static string? Text(string? text, int max = MaxText) => text?.Trim() is { Length: >= 2 } value ? Cut(value, max) : null;

    private static string Cut(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
