// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Discord;

/// <summary>Tokens from signing in with Discord (OAuth2). The access token proves the player's Discord account to a backend.</summary>
/// <param name="ExpiresIn">Seconds the access token lasts; <see cref="DiscordClient.RefreshAsync"/> gets new ones with the refresh token.</param>
public sealed record DiscordTokens(string AccessToken, string RefreshToken, int ExpiresIn);
