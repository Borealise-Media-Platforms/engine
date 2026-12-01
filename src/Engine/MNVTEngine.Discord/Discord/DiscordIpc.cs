// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-01.

using System.Buffers.Binary;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Text;
using Newtonsoft.Json.Linq;

namespace MNVTEngine.Discord;

/// <summary>
/// The Discord client's local IPC: frames of a little-endian opcode and length followed by UTF-8 JSON, over the pipe
/// <c>discord-ipc-0</c> to <c>-9</c> (Windows) or the Unix socket of that name in the runtime or temporary directory
/// (Linux, macOS; Flatpak and Snap installs in their subdirectories).
/// </summary>
internal static class DiscordIpc
{
    public const int Handshake = 0, Frame = 1, Close = 2, Ping = 3, Pong = 4;

    /// <summary>The longest frame read; Discord's replies are a few kilobytes.</summary>
    private const int MaxPayload = 64 * 1024;

    /// <summary>Where Discord puts its sockets, in the order its own clients look.</summary>
    private static readonly string[] RootVariables = ["XDG_RUNTIME_DIR", "TMPDIR", "TMP", "TEMP"];

    public static async Task Write(Stream stream, int opcode, JObject payload, CancellationToken cancel)
    {
        var body = Encoding.UTF8.GetBytes(payload.ToString(Newtonsoft.Json.Formatting.None));
        var frame = new byte[8 + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, opcode);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4), body.Length);
        body.CopyTo(frame, 8);
        await stream.WriteAsync(frame, cancel).ConfigureAwait(false);
        await stream.FlushAsync(cancel).ConfigureAwait(false);
    }

    /// <exception cref="InvalidDataException">The frame is too long or not JSON.</exception>
    public static async Task<(int Opcode, JObject Payload)> Read(Stream stream, CancellationToken cancel)
    {
        var header = new byte[8];
        await stream.ReadExactlyAsync(header, cancel).ConfigureAwait(false);
        var opcode = BinaryPrimitives.ReadInt32LittleEndian(header);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
        if (length is < 0 or > MaxPayload)
        {
            throw new InvalidDataException($"A Discord IPC frame of {length} bytes.");
        }

        var body = new byte[length];
        await stream.ReadExactlyAsync(body, cancel).ConfigureAwait(false);
        try
        {
            return (opcode, length == 0 ? [] : JObject.Parse(Encoding.UTF8.GetString(body)));
        }
        catch (Newtonsoft.Json.JsonReaderException ex)
        {
            throw new InvalidDataException("A Discord IPC frame that is not a JSON object.", ex);
        }
    }

    /// <summary>The first Discord client that answers; null when none runs.</summary>
    public static async Task<Stream?> Connect(CancellationToken cancel)
    {
        for (var i = 0; i < 10; i++)
        {
            if (await TryConnect($"discord-ipc-{i}", cancel).ConfigureAwait(false) is { } stream)
            {
                return stream;
            }
        }

        return null;
    }

    private static async Task<Stream?> TryConnect(string name, CancellationToken cancel)
    {
        if (OperatingSystem.IsWindows())
        {
            var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(200, cancel).ConfigureAwait(false);
                return pipe;
            }
            catch (TimeoutException)
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
                return null;
            }
        }

        foreach (var path in SocketPaths(name).Where(File.Exists))
        {
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), cancel).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException)
            {
                socket.Dispose(); // a socket file left behind by a Discord that quit
            }
        }

        return null;
    }

    private static IEnumerable<string> SocketPaths(string name)
    {
        var roots = RootVariables.Select(Environment.GetEnvironmentVariable).OfType<string>().Append("/tmp");
        foreach (var root in roots.Where(r => r.Length > 0).Distinct(StringComparer.Ordinal))
        {
            yield return Path.Combine(root, name);
            yield return Path.Combine(root, "app", "com.discordapp.Discord", name);
            yield return Path.Combine(root, "snap.discord", name);
        }
    }
}
