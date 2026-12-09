// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Discord;
using Borealise.Engine.Scenes;

namespace Borealise.Engine;

/// <summary>
/// The game's Discord connection (the Discord Social SDK, <see cref="DiscordClient"/>): Rich Presence on the player's
/// profile, invitations to join them, and signing in with Discord for their friends. Put it on an object that lives as
/// long as the game (DontDestroyOnLoad) with the Discord application's id; it runs the SDK every frame. Without an id,
/// or on a platform without the SDK, <see cref="Client"/> is null and nothing happens; without Discord running, the
/// activity simply shows nowhere. The activity clears when the component is destroyed.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "The client lives from its first use to OnDestroy, within the component's lifetime.")]
public sealed class DiscordPresence : Component
{
    private DiscordClient? _client;
    private bool _off;

    /// <summary>The Discord application's id (client id) from the developer portal; it is public, not a secret.</summary>
    [SerializeField]
    public string ApplicationId { get; set; } = "";

    /// <summary>
    /// The client, created on first use, so <see cref="ApplicationId"/> may be set after the component wakes; null
    /// without a valid id or the SDK's native library. Registers this executable as how Discord starts the game.
    /// </summary>
    public DiscordClient? Client
    {
        get
        {
            if (_client is not null || _off)
            {
                return _client;
            }

            if (!ulong.TryParse(ApplicationId.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            {
                _off = true;
                Log.Info("No Discord application id: Discord is off.");
                return null;
            }

            // Checked before the SDK's types are touched: a client made without the library fails in its constructor,
            // and its finalizer then calls into the missing library and takes the process down (Android has no build).
            if (!NativeLibrary.TryLoad(global::Discord.Sdk.NativeMethods.LibraryName, typeof(global::Discord.Sdk.Client).Assembly, null, out _))
            {
                _off = true;
                Log.Warn("The Discord SDK is not available on this platform: Discord is off.");
                return null;
            }

            try
            {
                var launch = Environment.ProcessPath is { } path ? $"\"{path}\"" : null;
                _client = new DiscordClient(id, GameLog.Factory.CreateLogger<DiscordClient>(), launch);
            }
            catch (DllNotFoundException ex)
            {
                _off = true;
                Log.Warn($"The Discord SDK is not available on this platform: {ex.Message}");
            }

            return _client;
        }
    }

    /// <summary>Whether the player signed in with Discord (<see cref="DiscordClient.SignedIn"/>).</summary>
    public bool SignedIn => _client?.SignedIn == true;

    /// <summary>The activity to show; null clears it (<see cref="DiscordClient.Set"/>).</summary>
    public void Set(DiscordActivity? activity) => Client?.Set(activity);

    public override void Update() => _client?.Update();

    public override void OnDestroy()
    {
        _off = true;
        _client?.Dispose();
        _client = null;
    }
}
