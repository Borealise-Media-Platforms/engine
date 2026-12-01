// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-01.

using Microsoft.Extensions.Logging;
using MNVTEngine.Discord;
using MNVTEngine.Scenes;

namespace MNVTEngine;

/// <summary>
/// Shows what the player does on their Discord profile (Rich Presence), through the Discord client on the same machine.
/// Put it on an object that lives as long as the game (DontDestroyOnLoad) with the Discord application's id, and call
/// <see cref="Set"/> whenever the game's state changes: updates are paced to Discord's limits and sent once Discord runs.
/// Without an id, or without Discord, it does nothing. The activity clears when the component is destroyed.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "The connection lives from the first Set to OnDestroy, within the component's lifetime.")]
public sealed class DiscordPresence : Component
{
    private DiscordRichPresence? _client;
    private bool _destroyed;

    /// <summary>The Discord application's id (client id) from the developer portal; it is public, not a secret.</summary>
    [SerializeField]
    public string ApplicationId { get; set; } = "";

    /// <summary>Whether Discord is connected and accepted the application.</summary>
    public bool Connected => _client?.Connected == true;

    /// <summary>
    /// The activity to show; null clears it. The first call connects, so <see cref="ApplicationId"/> may be set after
    /// the component wakes (added from code); without an id nothing happens.
    /// </summary>
    public void Set(DiscordActivity? activity)
    {
        if (_destroyed || (_client is null && ApplicationId.Trim().Length == 0))
        {
            return;
        }

        _client ??= new DiscordRichPresence(ApplicationId, GameLog.Factory.CreateLogger<DiscordRichPresence>());
        _client.Set(activity);
    }

    public override void OnDestroy()
    {
        _destroyed = true;
        _client?.Dispose();
        _client = null;
    }
}
