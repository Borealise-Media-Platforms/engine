// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Galaxy.Security;

namespace Borealise.Engine.Galaxy.Server;

/// <summary>Configuration for a <see cref="GameServer"/>.</summary>
public sealed class GameServerOptions
{
    /// <summary>The server's identity, used to authenticate it to clients that pin its public key. Null leaves the
    /// handshake unsigned (confidential and forward-secret, but open to a man-in-the-middle).</summary>
    public GalaxyIdentity? Identity { get; set; }

    /// <summary>UDP port to listen on. 0 lets the OS choose (useful in tests).</summary>
    public int Port { get; set; } = 7777;

    /// <summary>The one address of this machine to listen on, UDP and WebSocket alike; null (the default): all of them.
    /// <see cref="System.Net.IPAddress.Loopback"/> keeps the server to this machine.</summary>
    public System.Net.IPAddress? ListenAddress { get; set; }

    /// <summary>TCP port of a plain WebSocket listener for clients without UDP (browsers); 0 (the default) turns it
    /// off. Browsers on https need wss: put a TLS proxy in front of it.</summary>
    public int WebSocketPort { get; set; }

    /// <summary>A folder with a web build that the WebSocket port gives out too, so that the game and its server have one address; null: none.</summary>
    public string? WebFolder { get; set; }

    /// <summary>Maximum number of connected clients. Further connection attempts are refused as server-full.</summary>
    public int MaxClients { get; set; } = 64;

    /// <summary>Most of them from one address (<see cref="GalaxyServer.MaxConnectionsPerAddress"/>).</summary>
    public int MaxClientsPerAddress { get; set; } = GalaxyConstants.MaxConnectionsPerAddress;

    /// <summary>Messages taken from one client in a second; the rest is dropped (<see cref="GalaxyServer.MaxMessagesPerSecond"/>).</summary>
    public int MaxMessagesPerSecond { get; set; } = GalaxyConstants.MaxMessagesPerSecond;

    /// <summary>Simulation ticks per second. The loop keeps this rate as closely as the clock allows.</summary>
    public int TickRate { get; set; } = 30;

    /// <summary>A human-readable name for logs.</summary>
    public string Name { get; set; } = "Borealise.Engine Server";

    internal void Validate()
    {
        if (Port is < 0 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(Port), Port, "Port must be between 0 and 65535.");
        }

        if (WebSocketPort is < 0 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(WebSocketPort), WebSocketPort, "WebSocketPort must be between 0 and 65535.");
        }

        if (MaxClients < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxClients), MaxClients, "MaxClients must be at least 1.");
        }

        if (MaxMessagesPerSecond < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxMessagesPerSecond), MaxMessagesPerSecond, "MaxMessagesPerSecond must be at least 1.");
        }

        if (MaxClientsPerAddress < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxClientsPerAddress), MaxClientsPerAddress, "MaxClientsPerAddress must be at least 1.");
        }

        if (TickRate < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(TickRate), TickRate, "TickRate must be at least 1.");
        }
    }
}
