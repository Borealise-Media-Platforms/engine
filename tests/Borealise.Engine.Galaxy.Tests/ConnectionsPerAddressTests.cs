// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Borealise.Engine.Galaxy.Transport;

namespace Borealise.Engine.Galaxy.Tests;

/// <summary>How many connections one address may have, and whose address a browser behind a proxy counts for.</summary>
public sealed class ConnectionsPerAddressTests
{
    [Theory]
    [InlineData("203.0.113.5", "198.51.100.1", "203.0.113.5")] // not a proxy of ours: its word is not taken
    [InlineData("127.0.0.1", "198.51.100.1", "198.51.100.1")]
    [InlineData("127.0.0.1", "6.6.6.6, 198.51.100.1, 10.0.30.46", "198.51.100.1")] // what the client wrote itself comes first
    [InlineData("172.17.0.1", "2001:db8::7", "2001:db8::7")]
    [InlineData("127.0.0.1", "", null)]
    [InlineData("127.0.0.1", "192.168.1.4", null)]
    [InlineData("127.0.0.1", "198.51.100.1, nonsense", null)]
    public void AProxysClient_IsWhoItNames(string peer, string forwarded, string? client) =>
        Assert.Equal(client is null ? null : V6(client), ForwardedClient.Of(V6(peer), forwarded));

    [Fact]
    public void Browsers_AreCountedByTheirOwnAddress_NotTheProxys()
    {
        var port = FreeTcpPort();
        using var server = new GalaxyServer { MaxConnectionsPerAddress = 2 };
        server.Start(0, maxClients: 16, transport: new UdpWebSocketTransport(port));
        using var stop = new CancellationTokenSource();
        var entrance = Proxy(port, stop.Token);
        var clients = new List<GalaxyClient>();
        try
        {
            GalaxyClient Join(string from)
            {
                var client = new GalaxyClient();
                clients.Add(client);
                Assert.True(client.Connect(new Uri($"ws://127.0.0.1:{entrance}/{from}")));
                Pump(server, clients, () => client.State != GalaxyClientState.Connecting);
                return client;
            }

            foreach (var from in (string[])["198.51.100.1", "198.51.100.1", "198.51.100.2", "198.51.100.3"])
            {
                Assert.Equal(GalaxyClientState.Connected, Join(from).State);
            }

            Assert.Equal(GalaxyClientState.Disconnected, Join("198.51.100.1").State); // its third
            clients[0].Disconnect();
            Pump(server, clients, () => server.Clients.Count == 3);
            Assert.Equal(GalaxyClientState.Connected, Join("198.51.100.1").State); // a place is free again
        }
        finally
        {
            stop.Cancel();
            clients.ForEach(c => c.Dispose());
        }
    }

    [Fact]
    public void ABrowserThatClosesItsTab_IsGoneAtOnce()
    {
        var port = FreeTcpPort();
        using var server = new GalaxyServer();
        server.Start(0, maxClients: 16, transport: new UdpWebSocketTransport(port));
        var ended = new List<DisconnectReason>();
        server.ClientDisconnected += (_, reason) => ended.Add(reason);
        using var client = new GalaxyClient();
        Assert.True(client.Connect(new Uri($"ws://127.0.0.1:{port}/")));
        Pump(server, [client], () => client.State == GalaxyClientState.Connected);
        client.Dispose(); // no goodbye
        Pump(server, [], () => ended.Count > 0); // well under the 30 s of silence it may have
        Assert.Equal([DisconnectReason.Timeout], ended); // lost, not left: a game may hold its place
    }

    private static IPAddress V6(string address) => IPAddress.Parse(address) is { AddressFamily: AddressFamily.InterNetwork } v4 ? v4.MapToIPv6() : IPAddress.Parse(address);

    /// <summary>A proxy in front of <paramref name="target"/> that says the client is the address in the path.</summary>
    private static int Proxy(int target, CancellationToken stop)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        _ = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                var from = await listener.AcceptTcpClientAsync(stop);
                _ = Task.Run(() => PassAsync(from, target, stop), stop);
            }
        }, stop);
        stop.Register(listener.Stop);
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task PassAsync(TcpClient from, int target, CancellationToken stop)
    {
        using var to = new TcpClient();
        await to.ConnectAsync(IPAddress.Loopback, target, stop);
        var buffer = new byte[8192];
        var request = System.Text.Encoding.ASCII.GetString(buffer, 0, await from.GetStream().ReadAsync(buffer, stop));
        var named = request.Split(' ')[1].Trim('/');
        await to.GetStream().WriteAsync(System.Text.Encoding.ASCII.GetBytes(request.Replace("\r\n\r\n", $"\r\nX-Forwarded-For: {named}\r\n\r\n", StringComparison.Ordinal)), stop);
        await Task.WhenAny(from.GetStream().CopyToAsync(to.GetStream(), stop), to.GetStream().CopyToAsync(from.GetStream(), stop));
        from.Dispose();
    }

    private static int FreeTcpPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static void Pump(GalaxyServer server, List<GalaxyClient> clients, Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.ElapsedMilliseconds < 5000)
        {
            server.Tick();
            clients.ForEach(c => c.Tick());
            Thread.Sleep(1);
        }

        Assert.True(done());
    }
}
