// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-01.

using System.IO.Pipes;
using Microsoft.Extensions.Logging.Abstractions;
using MNVTEngine.Discord;
using Newtonsoft.Json.Linq;

namespace MNVTEngine.Discord.Tests;

/// <summary>The client against a stand-in Discord on a real named pipe (a Unix socket on Linux).</summary>
public sealed class DiscordRichPresenceTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(300);

    [Fact]
    public async Task SendsTheLatestActivity_AfterTheHandshake_AndAnswersPings()
    {
        var name = $"mnvt-discord-test-{Guid.NewGuid():N}";
        await using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var presence = new DiscordRichPresence("1234", NullLogger.Instance, c => Connect(name, c), TimeSpan.FromSeconds(30), Interval);
        presence.Set(new DiscordActivity(Details: "First"));

        await server.WaitForConnectionAsync(cancel.Token);
        var (opcode, handshake) = await DiscordIpc.Read(server, cancel.Token);
        Assert.Equal((DiscordIpc.Handshake, "1234"), (opcode, (string?)handshake["client_id"]));
        await DiscordIpc.Write(server, DiscordIpc.Frame, new JObject { ["cmd"] = "DISPATCH", ["evt"] = "READY" }, cancel.Token);

        var first = await DiscordIpc.Read(server, cancel.Token);
        Assert.Equal("SET_ACTIVITY", (string?)first.Payload["cmd"]);
        Assert.Equal("First", (string?)first.Payload["args"]!["activity"]!["details"]);

        // Within the interval only the last change goes out.
        presence.Set(new DiscordActivity(Details: "Second"));
        presence.Set(new DiscordActivity(Details: "Third"));
        var next = await DiscordIpc.Read(server, cancel.Token);
        Assert.Equal("Third", (string?)next.Payload["args"]!["activity"]!["details"]);
        Assert.True(presence.Connected);

        await DiscordIpc.Write(server, DiscordIpc.Ping, new JObject { ["n"] = 7 }, cancel.Token);
        var pong = await DiscordIpc.Read(server, cancel.Token);
        Assert.Equal((DiscordIpc.Pong, 7), (pong.Opcode, (int)pong.Payload["n"]!));

        presence.Set(null);
        var cleared = await DiscordIpc.Read(server, cancel.Token);
        Assert.Equal(JTokenType.Null, cleared.Payload["args"]!["activity"]!.Type);
    }

    [Fact]
    public async Task ARefusedHandshake_LeavesItDisconnected()
    {
        var name = $"mnvt-discord-test-{Guid.NewGuid():N}";
        await using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var presence = new DiscordRichPresence("bad", NullLogger.Instance, c => Connect(name, c), TimeSpan.FromSeconds(30), Interval);

        await server.WaitForConnectionAsync(cancel.Token);
        await DiscordIpc.Read(server, cancel.Token);
        await DiscordIpc.Write(server, DiscordIpc.Close, new JObject { ["code"] = 4000, ["message"] = "Invalid Client ID" }, cancel.Token);

        // The client hangs up instead of sending activities.
        var buffer = new byte[1];
        Assert.Equal(0, await server.ReadAsync(buffer, cancel.Token));
        Assert.False(presence.Connected);
    }

    private static async Task<Stream?> Connect(string name, CancellationToken cancel)
    {
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(cancel);
        return pipe;
    }
}
