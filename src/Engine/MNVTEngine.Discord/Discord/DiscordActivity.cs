// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-01.

using Newtonsoft.Json.Linq;

namespace MNVTEngine.Discord;

/// <summary>A link button under the activity (at most two); others see it, the player does not.</summary>
public sealed record DiscordButton(string Label, string Url);

/// <summary>
/// What a player's Discord profile shows while the game runs. Image keys name art uploaded to the Discord
/// application (Rich Presence assets) or are https URLs. Discord refuses text shorter than 2 characters, so such text is
/// left out; longer text is cut to Discord's limits.
/// </summary>
/// <param name="Details">The first line (where they are: a room, a level).</param>
/// <param name="State">The second line (what they do there).</param>
/// <param name="Start">Shown as time elapsed since then.</param>
/// <param name="PartySize">With <paramref name="PartyMax"/>: "(3 of 10)" after the state.</param>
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
    IReadOnlyList<DiscordButton>? Buttons = null)
{
    private const int MaxText = 128;

    /// <summary>The activity as Discord's SET_ACTIVITY expects it.</summary>
    public JObject ToJson()
    {
        var json = new JObject();
        Put(json, "details", Details);
        Put(json, "state", State);
        if (Start is { } start)
        {
            json["timestamps"] = new JObject { ["start"] = start.ToUnixTimeMilliseconds() };
        }

        var assets = new JObject();
        Put(assets, "large_image", LargeImage, 300);
        Put(assets, "large_text", LargeText);
        Put(assets, "small_image", SmallImage, 300);
        Put(assets, "small_text", SmallText);
        if (assets.Count > 0)
        {
            json["assets"] = assets;
        }

        if (PartyMax > 0)
        {
            var party = new JObject { ["size"] = new JArray(Math.Clamp(PartySize, 1, PartyMax), PartyMax) };
            Put(party, "id", PartyId);
            json["party"] = party;
        }

        if (Buttons is { Count: > 0 } buttons)
        {
            json["buttons"] = new JArray(buttons.Take(2).Select(b => new JObject { ["label"] = Cut(b.Label, 32), ["url"] = Cut(b.Url, 512) }));
        }

        return json;
    }

    private static void Put(JObject json, string name, string? text, int max = MaxText)
    {
        if (text?.Trim() is { Length: >= 2 } value)
        {
            json[name] = Cut(value, max);
        }
    }

    private static string Cut(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
