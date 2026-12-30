// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

using System.Diagnostics;

namespace Borealise.Engine.Galaxy.Tests;

/// <summary>Client and server over a real UDP loopback socket: the full handshake, encryption and message flow.</summary>
public sealed class EndToEndTests
{
    [Fact]
    public void Client_Connects_ExchangesMessagesBothWays_AndDisconnects()
    {
        using var server = new GalaxyServer();
        int port = server.Start(0, maxClients: 8).Port;

        var serverReceived = new List<string>();
        server.MessageReceived += (id, message) =>
        {
            serverReceived.Add(message.ReadString());
            Message reply = Message.Create(2);
            reply.Write("pong");
            server.Send(id, reply);
        };

        uint? disconnected = null;
        server.ClientDisconnected += (id, _) => disconnected = id;

        using var client = new GalaxyClient();
        bool connected = false;
        var clientReceived = new List<string>();
        client.Connected += () => connected = true;
        client.MessageReceived += message => clientReceived.Add(message.ReadString());

        Assert.True(client.Connect("127.0.0.1", port));
        Pump(server, client, () => connected, 5000);
        Assert.True(connected);

        Message ping = Message.Create(1);
        ping.Write("ping");
        client.Send(ping, DeliveryMethod.Reliable);

        Pump(server, client, () => clientReceived.Count > 0, 5000);
        Assert.Equal(["ping"], serverReceived);
        Assert.Equal(["pong"], clientReceived);

        client.Disconnect();
        Pump(server, client, () => disconnected is not null, 5000);
        Assert.NotNull(disconnected);
        Assert.Empty(server.Clients);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(30_000, false)]
    public void AFrozenClient_IsLostAfterTheUsualTime_UnlessTheServerWaitsForIt(int waits, bool lost)
    {
        using var server = new GalaxyServer();
        int port = server.Start(0, maxClients: 8).Port;
        uint id = 0;
        var gone = false;
        server.ClientConnected += c => id = c;
        server.ClientDisconnected += (_, _) => gone = true;
        using var client = new GalaxyClient();
        var connected = false;
        client.Connected += () => connected = true;
        Assert.True(client.Connect("127.0.0.1", port));
        Pump(server, client, () => connected, 5000);
        server.SetTimeout(id, waits);

        var frozen = Stopwatch.StartNew();
        while (frozen.ElapsedMilliseconds < GalaxyConstants.TimeoutMilliseconds + 500) // the client builds a world: only the server ticks
        {
            server.Tick();
            Thread.Sleep(5);
        }

        Assert.Equal(lost, gone);
        if (!lost)
        {
            var heard = false;
            client.MessageReceived += _ => heard = true;
            server.Send(id, Message.Create(2));
            Pump(server, client, () => heard, 5000);
            Assert.True(heard); // and the client did not give the server up either
        }
    }

    [Fact]
    public void AClient_OverItsMessageBudget_IsCutShort_AndAFloodingOneIsDisconnected()
    {
        using var server = new GalaxyServer { MaxMessagesPerSecond = 10 };
        int port = server.Start(0, maxClients: 8).Port;
        var received = 0;
        server.MessageReceived += (_, _) => received++;
        DisconnectReason? dropped = null;
        server.ClientDisconnected += (_, reason) => dropped = reason;

        using var client = new GalaxyClient();
        bool connected = false;
        client.Connected += () => connected = true;
        Assert.True(client.Connect("127.0.0.1", port));
        Pump(server, client, () => connected, 5000);

        void Burst(int count)
        {
            for (var i = 0; i < count; i++)
            {
                Message message = Message.Create(1);
                message.Write(i);
                client.Send(message, DeliveryMethod.Unreliable);
            }
        }

        Burst(30); // three times the budget: cut to it, still connected
        Pump(server, client, () => received + server.DroppedOverBudget >= 30, 2000);
        Assert.Equal(10, received);
        Assert.Equal(20, server.DroppedOverBudget);
        Assert.Null(dropped);

        Burst(30); // over four times it within the second: a flood
        Pump(server, client, () => dropped is not null, 2000);
        Assert.Equal(DisconnectReason.ProtocolError, dropped);
        Assert.Equal(10, received);
    }

    [Fact]
    public void AClientKickedByAHandler_GetsNoMoreOfItsDatagramDelivered_AndIsDisconnectedOnce()
    {
        using var server = new GalaxyServer();
        int port = server.Start(0, maxClients: 8).Port;
        var received = 0;
        server.MessageReceived += (id, _) =>
        {
            received++;
            server.Disconnect(id);
        };
        var disconnects = 0;
        server.ClientDisconnected += (_, _) => disconnects++;

        using var client = new GalaxyClient();
        bool connected = false;
        client.Connected += () => connected = true;
        Assert.True(client.Connect("127.0.0.1", port));
        Pump(server, client, () => connected, 5000);

        for (var i = 0; i < 3; i++) // coalesced into one datagram
        {
            client.Send(Message.Create(1), DeliveryMethod.Unreliable);
        }

        Pump(server, client, () => disconnects > 0, 2000);
        Pump(server, client, () => false, 100);
        Assert.Equal(1, received);
        Assert.Equal(1, disconnects);
        Assert.Empty(server.Clients);
    }

    [Theory]
    [InlineData(null, 100)]
    [InlineData(40.0, 100)]
    [InlineData(200.0, 300)]
    public void Retransmits_WaitLongerOnASlowLink(double? roundTripMs, long expected) =>
        Assert.Equal(expected, Reliability.ReliableChannel.RetransmitAfter(roundTripMs));

    [Fact]
    public void Reliable_IsStalled_OnlyWhileNothingIsAcknowledged()
    {
        var channel = new Reliability.ReliableChannel();
        Assert.False(channel.Stalled(10_000, 1000)); // nothing waiting
        channel.TryEnqueue([1], 0, out ushort first);
        channel.TryEnqueue([2], 500, out _);
        Assert.False(channel.Stalled(999, 1000));
        Assert.True(channel.Stalled(1000, 1000));
        channel.ProcessAck(first, 0, 1200); // an ack that clears one: the peer still listens
        Assert.False(channel.Stalled(2100, 1000));
        Assert.True(channel.Stalled(2200, 1000));
    }

    [Fact]
    public void Reliable_AcknowledgesARetransmit_OlderThanTheAckBits()
    {
        var sender = new Reliability.ReliableChannel();
        var receiver = new Reliability.ReliableChannel();
        List<byte[]> delivered = [];
        for (int i = 0; i <= 40; i++)
        {
            sender.TryEnqueue([(byte)i], 0, out ushort sequence);
            receiver.Receive(sequence, [(byte)i], delivered);
        }

        receiver.TryTakeAck(out ushort latest, out uint bits);
        sender.ProcessAck(latest, bits, 0); // the acks of 0..7 were lost: only 8..40 cleared
        Assert.Equal(8, sender.InFlight);

        receiver.Receive(0, [0], delivered); // the sender retransmits 0
        Assert.Equal([(ushort)0], receiver.TakeLateAcks());
        sender.ProcessAck(0, 0, 0);
        Assert.Equal(7, sender.InFlight);
        Assert.Empty(receiver.TakeLateAcks());
    }

    [Fact]
    public void Server_RefusesConnections_BeyondItsLimit()
    {
        using var server = new GalaxyServer();
        int port = server.Start(0, maxClients: 1).Port;

        using var first = new GalaxyClient();
        using var second = new GalaxyClient();
        bool firstConnected = false;
        DisconnectReason? secondReason = null;
        first.Connected += () => firstConnected = true;
        second.Disconnected += reason => secondReason = reason;

        Assert.True(first.Connect("127.0.0.1", port));
        Pump(server, first, () => firstConnected, 5000);
        Assert.True(firstConnected);

        Assert.True(second.Connect("127.0.0.1", port));
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 5000 && secondReason is null;)
        {
            server.Tick();
            first.Tick();
            second.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(DisconnectReason.Rejected, secondReason);
        Assert.Single(server.Clients);
    }

    private static void Pump(GalaxyServer server, GalaxyClient client, Func<bool> done, int timeoutMs)
    {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.ElapsedMilliseconds < timeoutMs)
        {
            server.Tick();
            client.Tick();
            Thread.Sleep(1);
        }
    }
}
