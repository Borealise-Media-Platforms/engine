// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-01.

namespace MNVTEngine.Discord;

/// <summary>A Discord friend of the signed-in player.</summary>
/// <param name="Name">Their display name, as Discord shows it (any characters, decorative ones included).</param>
/// <param name="Username">Their unique Discord username: lowercase letters, digits, "_" and "." only.</param>
/// <param name="InGame">Playing this game now (its Rich Presence is this application's).</param>
public sealed record DiscordFriend(ulong Id, string Name, string Username, bool Online, bool InGame);
