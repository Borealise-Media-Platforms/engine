// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Buffers;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

namespace Borealise.Engine.Galaxy.Transport;

/// <summary>
/// The server's end of Galaxy over WebSocket: a plain (ws) listener on a TCP port, each connection one peer whose binary
/// messages are its datagrams, reported from the connection's own address. For wss, put a TLS proxy in front of it.
/// The server above handles these peers exactly as UDP ones (handshake, cookies, encryption, limits).
/// </summary>
public sealed class WebSocketServerTransport : ITransport
{
    private const int MaxPeers = 4096;
    private const int MaxRequestBytes = 8192;
    private const int MaxQueued = 4096;
    private const int PeerQueue = 256;
    private static readonly TimeSpan UpgradeTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(10);

    private readonly ConcurrentQueue<(byte[] Buffer, int Length, IPEndPoint Remote)> _received = new();
    private readonly ConcurrentDictionary<IPEndPoint, (Channel<byte[]> Outgoing, IPAddress? Client)> _peers = new();
    private readonly AutoResetEvent _arrived = new(false);
    private readonly CancellationTokenSource _stop = new();
    private TcpListener? _listener;

    /// <summary>What an ordinary request for a page gets; null (the default): nothing but WebSockets are answered.</summary>
    public WebFiles? Files { get; init; }

    /// <summary>Listens on <paramref name="local"/> (TCP; the UDP port of the same number is a different port).</summary>
    public IPEndPoint Bind(IPEndPoint local)
    {
        ArgumentNullException.ThrowIfNull(local);
        var listener = local.Address.Equals(IPAddress.Any) || local.Address.Equals(IPAddress.IPv6Any)
            ? TcpListener.Create(local.Port)
            : new TcpListener(local);
        listener.Start();
        _listener = listener;
        _ = AcceptLoopAsync(listener);
        return (IPEndPoint)listener.LocalEndpoint;
    }

    /// <summary>True for an endpoint this transport has a connection for.</summary>
    public bool Owns(IPEndPoint remote) => _peers.ContainsKey(remote);

    /// <summary>
    /// Whose connection it is: the peer's own address or, when it is a proxy on this machine or network, the client the
    /// proxy names in <c>X-Forwarded-For</c>; null when it names none. Every browser player comes through one proxy, and
    /// counted by its address they would share one address's few connections.
    /// </summary>
    public IPAddress? ClientOf(IPEndPoint remote) => _peers.TryGetValue(remote, out var peer) ? peer.Client : null;

    public bool TryReceive(Span<byte> buffer, out int length, out IPEndPoint remote)
    {
        (length, remote) = (0, new IPEndPoint(IPAddress.IPv6Any, 0));
        while (_received.TryDequeue(out var datagram))
        {
            try
            {
                if (datagram.Length <= buffer.Length)
                {
                    datagram.Buffer.AsSpan(0, datagram.Length).CopyTo(buffer);
                    (length, remote) = (datagram.Length, datagram.Remote);
                    return true;
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(datagram.Buffer);
            }
        }

        return false;
    }

    public bool WaitForData(int timeoutMilliseconds) => !_received.IsEmpty || _arrived.WaitOne(Math.Max(0, timeoutMilliseconds));

    public void Send(ReadOnlySpan<byte> data, IPEndPoint remote)
    {
        ArgumentNullException.ThrowIfNull(remote);
        if (_peers.TryGetValue(remote, out var peer))
        {
            peer.Outgoing.Writer.TryWrite(data.ToArray());
        }
    }

    private async Task AcceptLoopAsync(TcpListener listener)
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException or ObjectDisposedException)
            {
                if (_stop.IsCancellationRequested)
                {
                    return;
                }

                continue;
            }

            _ = ServeAsync(client);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            var remote = (IPEndPoint)client.Client.RemoteEndPoint!;
            remote = remote.AddressFamily == AddressFamily.InterNetwork ? new IPEndPoint(remote.Address.MapToIPv6(), remote.Port) : remote;
            client.NoDelay = true;
            var stream = client.GetStream();
            try
            {
                using var upgrade = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                upgrade.CancelAfter(UpgradeTimeout);
                if (_peers.Count >= MaxPeers || await UpgradeAsync(stream, upgrade).ConfigureAwait(false) is not { } forwarded)
                {
                    return;
                }

                using var socket = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = TimeSpan.FromSeconds(20) });
                var outgoing = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(PeerQueue) { SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite });
                if (!_peers.TryAdd(remote, (outgoing, ForwardedClient.Of(remote.Address, forwarded))))
                {
                    return;
                }

                try
                {
                    var sending = SendLoopAsync(socket, outgoing.Reader);
                    await ReceiveLoopAsync(socket, remote).ConfigureAwait(false);
                    outgoing.Writer.TryComplete();
                    await sending.ConfigureAwait(false);
                }
                finally
                {
                    _peers.TryRemove(remote, out _);
                    outgoing.Writer.TryComplete();
                }
            }
            catch (Exception ex) when (ex is IOException or SocketException or WebSocketException or OperationCanceledException or ObjectDisposedException or ChannelClosedException or UnauthorizedAccessException or UriFormatException)
            {
            }
        }
    }

    /// <summary>Reads the HTTP upgrade request and answers it (RFC 6455); its X-Forwarded-For, empty without one. A page gets its file (<see cref="Files"/>), anything else a 400; both null.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350", Justification = "RFC 6455 fixes SHA-1 for the handshake's accept key; it protects nothing.")]
    private async Task<string?> UpgradeAsync(NetworkStream stream, CancellationTokenSource limit)
    {
        var cancellation = limit.Token;
        var request = new byte[MaxRequestBytes];
        var length = 0;
        int end;
        while ((end = request.AsSpan(0, length).IndexOf("\r\n\r\n"u8)) < 0)
        {
            if (length == request.Length)
            {
                return null;
            }

            var read = await stream.ReadAsync(request.AsMemory(length), cancellation).ConfigureAwait(false);
            if (read == 0)
            {
                return null;
            }

            length += read;
        }

        if (end + 4 != length)
        {
            return null;
        }

        string? key = null;
        var forwarded = "";
        var (upgrade, brotli) = (false, false);
        var lines = Encoding.ASCII.GetString(request, 0, end).Split("\r\n");
        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                continue;
            }

            var name = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            if (name.Equals("Sec-WebSocket-Key", StringComparison.OrdinalIgnoreCase))
            {
                key = value;
            }
            else if (name.Equals("X-Forwarded-For", StringComparison.OrdinalIgnoreCase))
            {
                forwarded = forwarded.Length == 0 ? value : $"{forwarded},{value}";
            }
            else if (name.Equals("Upgrade", StringComparison.OrdinalIgnoreCase))
            {
                upgrade = value.Equals("websocket", StringComparison.OrdinalIgnoreCase);
            }
            else if (name.Equals("Accept-Encoding", StringComparison.OrdinalIgnoreCase))
            {
                brotli = value.Split(',').Any(v => v.Trim().Split(';')[0].Equals("br", StringComparison.OrdinalIgnoreCase));
            }
        }

        if (Files is { } files && !upgrade && lines[0].Split(' ') is ["GET", var target, _])
        {
            limit.CancelAfter(DownloadTimeout);
            await files.AnswerAsync(stream, target, brotli, cancellation).ConfigureAwait(false);
            return null;
        }

        if (!lines[0].StartsWith("GET ", StringComparison.Ordinal) || !upgrade || key is not { Length: > 0 and <= 64 })
        {
            await stream.WriteAsync("HTTP/1.1 400 Bad Request\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), cancellation).ConfigureAwait(false);
            return null;
        }

        var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        var response = $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(response), cancellation).ConfigureAwait(false);
        return forwarded;
    }

    private async Task ReceiveLoopAsync(WebSocket socket, IPEndPoint remote)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(GalaxyConstants.MaxDatagramSize);
        try
        {
            while (socket.State == WebSocketState.Open)
            {
                var result = await socket.ReceiveAsync(buffer.AsMemory(0, GalaxyConstants.MaxDatagramSize), _stop.Token).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close || !result.EndOfMessage || result.MessageType != WebSocketMessageType.Binary)
                {
                    return;
                }

                if (result.Count == 0 || _received.Count >= MaxQueued)
                {
                    continue;
                }

                _received.Enqueue((buffer, result.Count, remote));
                _arrived.Set();
                buffer = ArrayPool<byte>.Shared.Rent(GalaxyConstants.MaxDatagramSize);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private async Task SendLoopAsync(WebSocket socket, ChannelReader<byte[]> outgoing)
    {
        await foreach (var datagram in outgoing.ReadAllAsync(_stop.Token).ConfigureAwait(false))
        {
            await socket.SendAsync(datagram, WebSocketMessageType.Binary, endOfMessage: true, _stop.Token).ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener?.Stop();
        _listener = null;
        foreach (var peer in _peers.Values)
        {
            peer.Outgoing.Writer.TryComplete();
        }

        while (_received.TryDequeue(out var datagram))
        {
            ArrayPool<byte>.Shared.Return(datagram.Buffer);
        }
    }
}
