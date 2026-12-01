// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-01.

using MNVTEngine.Discord;

namespace MNVTEngine.Discord.Tests;

public sealed class DiscordActivityTests
{
    [Fact]
    public void ToJson_KeepsDiscordsLimits()
    {
        var start = DateTimeOffset.FromUnixTimeMilliseconds(1_700_000_000_000);
        var json = new DiscordActivity(
            Details: new string('a', 200),
            State: "x",
            Start: start,
            LargeImage: "logo",
            PartySize: 0,
            PartyMax: 300,
            Buttons: [new("One", "https://a"), new("Two", "https://b"), new("Three", "https://c")]).ToJson();

        Assert.Equal(128, ((string)json["details"]!).Length);
        Assert.Null(json["state"]); // Discord refuses text shorter than two characters
        Assert.Equal(1_700_000_000_000, (long)json["timestamps"]!["start"]!);
        Assert.Equal("logo", (string)json["assets"]!["large_image"]!);
        Assert.Null(json["assets"]!["small_image"]);
        Assert.Equal([1, 300], json["party"]!["size"]!.Select(v => (int)v));
        Assert.Equal(2, json["buttons"]!.Count());
    }

    [Fact]
    public void ToJson_LeavesOutWhatIsNotSet()
    {
        var json = new DiscordActivity(Details: "In the Hub").ToJson();

        Assert.Equal(["details"], json.Properties().Select(p => p.Name));
    }
}
