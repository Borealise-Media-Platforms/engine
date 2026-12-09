// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Diagnostics;

namespace Borealise.Engine.Galaxy.Tests;

/// <summary>Round trip and the peer's clock: the estimator, and both sides of a real loopback connection.</summary>
public sealed class LinkTimingTests
{
    [Fact]
    public void TheRoundTrip_IsSmoothed_AndTheClock_ComesFromTheFastestRecentSample()
    {
        var timing = new LinkTiming();
        Assert.Null(timing.RoundTripMs);

        // The peer is 5000 ms ahead. A 100 ms trip guesses the offset from half of it; a 20 ms one is closer.
        timing.Observe(sentMs: 0, receivedMs: 100, peerUnixMs: 1_005_030, localUnixMs: 1_000_100); // true one-way out: 30 ms
        Assert.Equal((100, 100), (timing.RoundTripMs, timing.LastRoundTripMs));
        Assert.Equal(4980, timing.ClockOffsetMs);

        timing.Observe(sentMs: 1000, receivedMs: 1020, peerUnixMs: 1_006_010, localUnixMs: 1_001_020);
        Assert.Equal(60, timing.RoundTripMs); // the first samples are averaged: a slow first one fades at once
        Assert.Equal(5000, timing.ClockOffsetMs);

        timing.Observe(sentMs: 2000, receivedMs: 2300, peerUnixMs: 1_007_250, localUnixMs: 1_002_300); // slow and lopsided
        Assert.Equal(5000, timing.ClockOffsetMs); // the fast sample still wins

        for (var i = 0; i < LinkTiming.Window; i++)
        {
            timing.Observe(sentMs: 3000 + (i * 1000), receivedMs: 3200 + (i * 1000), peerUnixMs: 1_008_100 + (i * 1000), localUnixMs: 1_003_200 + (i * 1000));
        }

        Assert.Equal(5000, timing.ClockOffsetMs); // the fast one aged out; these agree on 5000
        Assert.Equal(184.9267578125, timing.RoundTripMs); // the mean of the first 8, then 1/8 of each new sample
    }

    [Fact]
    public void BothSides_MeasureTheRoundTrip_AndTheClientKnowsTheServersClock()
    {
        using var server = new GalaxyServer();
        int port = server.Start(0, maxClients: 2).Port;
        uint? id = null;
        server.ClientConnected += client => id = client;
        using var client = new GalaxyClient();
        Assert.True(client.Connect("127.0.0.1", port));

        var clock = Stopwatch.StartNew();
        while ((client.RoundTripMs is null || id is null || server.RoundTripMs(id.Value) is null) && clock.ElapsedMilliseconds < 5000)
        {
            server.Tick();
            client.Tick();
            Thread.Sleep(1);
        }

        Assert.InRange(client.RoundTripMs!.Value, 0, 1000);
        Assert.InRange(server.RoundTripMs(id!.Value)!.Value, 0, 1000);
        Assert.InRange(client.ServerClockOffsetMs!.Value, -1000, 1000); // the same machine's clock
        Assert.InRange(client.ServerUnixTimeMs!.Value - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), -1000, 1000);
        Assert.Null(server.RoundTripMs(12345));
    }

    [Fact]
    public void Service_TakesDatagramsInBetweenTicks_AsSoonAsTheyArrive()
    {
        using var server = new GalaxyServer();
        int port = server.Start(0, maxClients: 2).Port;
        var received = 0;
        server.MessageReceived += (_, _) => received++;
        using var client = new GalaxyClient();
        Assert.True(client.Connect("127.0.0.1", port));
        var clock = Stopwatch.StartNew();
        while (client.State != GalaxyClientState.Connected && clock.ElapsedMilliseconds < 5000)
        {
            server.Tick();
            client.Tick();
            Thread.Sleep(1);
        }

        Message message = Message.Create(1);
        client.Send(message, DeliveryMethod.Reliable);
        client.Tick(); // flushed
        clock.Restart();
        while (received == 0 && clock.ElapsedMilliseconds < 2000)
        {
            server.Service(500); // no Tick: only the wait between ticks
        }

        Assert.Equal(1, received);
        Assert.InRange(clock.ElapsedMilliseconds, 0, 400); // woken by the datagram, not by the timeout
    }

    [Fact]
    public void AClientTickingOncePerFrame_MeasuresTheNetwork_NotItsFrameTime()
    {
        using var server = new GalaxyServer();
        int port = server.Start(0, maxClients: 2).Port;
        using var stop = new CancellationTokenSource();
        var serverThread = new Thread(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                server.Tick();
                server.Service(5); // pongs leave as soon as pings arrive
            }
        });
        serverThread.Start();
        try
        {
            using var client = new GalaxyClient();
            Assert.True(client.Connect("127.0.0.1", port));
            var clock = Stopwatch.StartNew();
            while (client.RoundTripMs is null && clock.ElapsedMilliseconds < 5000)
            {
                client.Tick();
                Thread.Sleep(60); // a slow frame: the pong waits for the next tick
            }

            Assert.NotNull(client.RoundTripMs);
            Assert.InRange(client.RoundTripMs.Value, 0, 30); // stamped when it arrived, not when the next frame read it (~60)
        }
        finally
        {
            stop.Cancel();
            serverThread.Join();
        }
    }
}
