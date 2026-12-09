// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Discord;

namespace Borealise.Engine.Discord.Tests;

public sealed class DiscordActivityTests
{
    [Fact]
    public void ToSdk_KeepsDiscordsLimits()
    {
        using var activity = new DiscordActivity(
            Details: new string('a', 200),
            State: "x",
            Start: DateTimeOffset.FromUnixTimeMilliseconds(1_700_000_000_000),
            LargeImage: "logo",
            PartyMax: 300,
            PartyId: "club",
            Buttons: [new("One", "https://a"), new("Two", "https://b"), new("Three", "https://c")]).ToSdk();

        Assert.Equal(128, activity.Details()!.Length);
        Assert.Null(activity.State()); // Discord refuses text shorter than two characters
        Assert.Equal(1_700_000_000_000UL, activity.Timestamps()!.Start());
        Assert.Equal("logo", activity.Assets()!.LargeImage());
        Assert.Equal((1, 300, "club"), (activity.Party()!.CurrentSize(), activity.Party()!.MaxSize(), activity.Party()!.Id()));
        Assert.Equal(2, activity.GetButtons().Length);
    }

    [Fact]
    public void ATrack_IsListenedTo_WithAProgressBar()
    {
        var start = DateTimeOffset.FromUnixTimeMilliseconds(1_700_000_000_000);
        using var activity = new DiscordActivity(Details: "Song", Start: start, End: start.AddMinutes(3), Listening: true).ToSdk();

        Assert.Equal(global::Discord.Sdk.ActivityTypes.Listening, activity.Type());
        Assert.Equal(global::Discord.Sdk.StatusDisplayTypes.Details, activity.StatusDisplayType());
        Assert.Equal((1_700_000_000_000UL, 1_700_000_180_000UL), (activity.Timestamps()!.Start(), activity.Timestamps()!.End()));
    }

    [Fact]
    public void AJoinSecret_NeedsAParty_AndReplacesTheButtons()
    {
        using var alone = new DiscordActivity(Details: "In the Hub", JoinSecret: "hub").ToSdk();
        Assert.Null(alone.Secrets());

        using var party = new DiscordActivity(PartySize: 3, PartyMax: 300, PartyId: "hub", JoinSecret: "hub", Buttons: [new("Site", "https://a")]).ToSdk();
        Assert.Equal("hub", party.Secrets()!.Join());
        Assert.Empty(party.GetButtons());
    }
}
