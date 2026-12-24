// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

namespace Borealise.Engine.Galaxy;

/// <summary>Protocol-wide limits and timings shared by the client and the server.</summary>
public static class GalaxyConstants
{
    /// <summary>Bumped whenever the wire format changes; a client and server must match to connect.</summary>
    public const int ProtocolVersion = 3;

    /// <summary>
    /// Default for <see cref="GalaxyServer.MaxMessagesPerSecond"/>: messages a server takes from one client in a second.
    /// Beyond it they are dropped; at <see cref="FloodFactor"/> times it the client is disconnected.
    /// </summary>
    public const int MaxMessagesPerSecond = 600;

    /// <summary>How many times <see cref="GalaxyServer.MaxMessagesPerSecond"/> in one second ends a client's connection.</summary>
    public const int FloodFactor = 4;

    /// <summary>Default for <see cref="GalaxyServer.MaxConnectionsPerAddress"/>; a basic per-source flood limit.</summary>
    public const int MaxConnectionsPerAddress = 16;

    /// <summary>Most <see cref="GalaxyProbe"/> probes a server answers in a second, from everyone together.</summary>
    public const int MaxProbesPerSecond = 256;

    /// <summary>Largest UDP payload the protocol will send or accept, chosen to stay under a typical path MTU so a
    /// datagram is not fragmented by IP. Anything larger is dropped as malformed.</summary>
    public const int MaxDatagramSize = 1200;

    /// <summary>Largest application message body. A message above <see cref="MaxFragmentPayload"/> is split across
    /// several datagrams and reassembled by the receiver.</summary>
    public const int MaxMessageSize = 64 * 1024;

    /// <summary>Largest message chunk carried in one datagram; messages above this are fragmented.</summary>
    public const int MaxFragmentPayload = 1024;

    /// <summary>Most fragments one message may be split into (<see cref="MaxMessageSize"/> / <see cref="MaxFragmentPayload"/>).</summary>
    public const int MaxFragmentsPerMessage = MaxMessageSize / MaxFragmentPayload;

    /// <summary>Most partially-received fragmented messages a connection reassembles at once; bounds memory from a
    /// peer that sends endless incomplete groups.</summary>
    public const int MaxFragmentGroups = 64;

    /// <summary>A connection with no datagram received for this long is considered lost.</summary>
    public const int TimeoutMilliseconds = 5000;

    /// <summary>
    /// <see cref="TimeoutMilliseconds"/> for a connection over WebSocket. A browser client runs on one thread, so a long
    /// frame (world load, audio decode, GC) stops its keep-alives; TCP already reports a dead link by closing the socket.
    /// </summary>
    public const int WebSocketTimeoutMilliseconds = 30000;

    /// <summary>
    /// How long a client over WebSocket hears nothing, counted only while it ticks, before it gives the link up. A phone
    /// that went from Wi-Fi to its own network can hold a dead socket for minutes that nobody closed, and a frozen page
    /// is no silence: what arrived meanwhile waits for it.
    /// </summary>
    public const int WebSocketSilenceMilliseconds = 10000;

    /// <summary>
    /// A connection whose reliable messages wait this many timeouts with none acknowledged is lost, even if the peer
    /// still sends: it receives nothing (a frozen game, a one-way link).
    /// </summary>
    public const int StalledTimeouts = 2;

    /// <summary>When otherwise idle, a keep-alive is sent this often so the peer's timeout does not trip.</summary>
    public const int HeartbeatMilliseconds = 1000;

    /// <summary>Each side pings the other this often to measure the round trip and the peer's clock (<see cref="LinkTiming"/>).</summary>
    public const int PingMilliseconds = 1000;

    /// <summary>A reliable message with no acknowledgement after this long is retransmitted.</summary>
    public const int RetransmitMilliseconds = 100;

    /// <summary>Upper bound on unacknowledged reliable messages per connection; further reliable sends are refused
    /// until acks free space, so a stalled peer cannot grow memory without bound.</summary>
    public const int MaxReliableInFlight = 512;

    /// <summary>Anti-replay window (in datagrams) for the encrypted transport; reordering within it is accepted,
    /// duplicates and anything older are dropped.</summary>
    public const int ReplayWindowSize = 1024;
}
