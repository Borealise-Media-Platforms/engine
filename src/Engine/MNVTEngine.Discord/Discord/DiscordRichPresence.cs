// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-01.

using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;

namespace MNVTEngine.Discord;

/// <summary>
/// Keeps the player's Discord activity in step with <see cref="Set"/>, on a background task: it connects to the local
/// Discord client when one runs (and again after Discord restarts), sends the latest activity, and never sends faster
/// than Discord allows (five updates in 20 seconds), so a game may call <see cref="Set"/> as often as it likes. Without
/// Discord nothing happens; the activity clears when this is disposed or the process ends.
/// </summary>
public sealed partial class DiscordRichPresence : IDisposable
{
    private readonly string _applicationId;
    private readonly ILogger _logger;
    private readonly Func<CancellationToken, Task<Stream?>> _connect;
    private readonly TimeSpan _retry, _interval;
    private readonly SemaphoreSlim _changed = new(0, 1);
    private readonly SemaphoreSlim _writing = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _lock = new();
    private readonly Task _loop;
    private DiscordActivity? _activity;
    private bool _dirty;

    /// <param name="applicationId">The Discord application's id (its client id, public), from the developer portal.</param>
    public DiscordRichPresence(string applicationId, ILogger logger)
        : this(applicationId, logger, DiscordIpc.Connect, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(4))
    {
    }

    internal DiscordRichPresence(string applicationId, ILogger logger, Func<CancellationToken, Task<Stream?>> connect, TimeSpan retry, TimeSpan interval)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationId);
        (_applicationId, _logger, _connect, _retry, _interval) = (applicationId.Trim(), logger ?? throw new ArgumentNullException(nameof(logger)), connect, retry, interval);
        _loop = Task.Run(() => Run(_stop.Token));
    }

    /// <summary>Whether a Discord client is connected and accepted the application.</summary>
    public bool Connected { get; private set; }

    /// <summary>The activity to show; null clears it. Sent when Discord is (or later becomes) available.</summary>
    public void Set(DiscordActivity? activity)
    {
        lock (_lock)
        {
            if (Equals(activity, _activity))
            {
                return;
            }

            (_activity, _dirty) = (activity, true);
            if (_changed.CurrentCount == 0)
            {
                _changed.Release();
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        // The loop ends at its next await; a stuck pipe must not hold up the game's shutdown.
        if (_loop.Wait(TimeSpan.FromSeconds(1)))
        {
            _changed.Dispose();
            _writing.Dispose();
        }

        _stop.Dispose();
    }

    private async Task Run(CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            try
            {
                if (await _connect(cancel).ConfigureAwait(false) is { } stream)
                {
                    await using (stream.ConfigureAwait(false))
                    {
                        await Session(stream, cancel).ConfigureAwait(false);
                    }
                }

                await Task.Delay(_retry, cancel).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Net.Sockets.SocketException or ObjectDisposedException or UnauthorizedAccessException)
            {
                Connected = false;
                LogLost(_logger, ex.Message);
                await Task.Delay(_retry, cancel).ConfigureAwait(false);
            }
        }
    }

    private async Task Session(Stream stream, CancellationToken cancel)
    {
        await DiscordIpc.Write(stream, DiscordIpc.Handshake, new JObject { ["v"] = 1, ["client_id"] = _applicationId }, cancel).ConfigureAwait(false);
        var (opcode, ready) = await DiscordIpc.Read(stream, cancel).ConfigureAwait(false);
        if (opcode != DiscordIpc.Frame || (string?)ready["evt"] != "READY")
        {
            LogRefused(_logger, (string?)ready["message"] ?? ready.ToString());
            return;
        }

        Connected = true;
        LogConnected(_logger, (string?)ready["data"]?["user"]?["username"] ?? "?");
        lock (_lock)
        {
            _dirty = true; // a new Discord session starts empty
        }

        // Ends the wait for a change when the connection ends, so it cannot take a change meant for the next one.
        using var session = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var reading = Read(stream, cancel);
        try
        {
            while (true)
            {
                if (await Task.WhenAny(Changed(session.Token), reading).ConfigureAwait(false) == reading)
                {
                    await reading.ConfigureAwait(false); // ended: rethrows what broke the connection
                    return;
                }

                DiscordActivity? activity;
                lock (_lock)
                {
                    if (!_dirty)
                    {
                        continue;
                    }

                    (activity, _dirty) = (_activity, false);
                }

                await Send(stream, activity, cancel).ConfigureAwait(false);
                await Task.Delay(_interval, cancel).ConfigureAwait(false);
            }
        }
        finally
        {
            Connected = false;
            await session.CancelAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Waits for a change, or returns at once when one is waiting (the first send of a session).</summary>
    private Task Changed(CancellationToken cancel)
    {
        lock (_lock)
        {
            return _dirty ? Task.CompletedTask : _changed.WaitAsync(cancel);
        }
    }

    private async Task Send(Stream stream, DiscordActivity? activity, CancellationToken cancel)
    {
        var args = new JObject { ["pid"] = Environment.ProcessId, ["activity"] = activity?.ToJson() ?? (JToken)JValue.CreateNull() };
        await Write(stream, DiscordIpc.Frame, new JObject { ["cmd"] = "SET_ACTIVITY", ["args"] = args, ["nonce"] = Guid.NewGuid().ToString("N") }, cancel).ConfigureAwait(false);
    }

    /// <summary>Discord's replies: pings are answered; refused activities are logged (they keep the last one shown).</summary>
    private async Task Read(Stream stream, CancellationToken cancel)
    {
        while (true)
        {
            var (opcode, payload) = await DiscordIpc.Read(stream, cancel).ConfigureAwait(false);
            switch (opcode)
            {
                case DiscordIpc.Ping:
                    await Write(stream, DiscordIpc.Pong, payload, cancel).ConfigureAwait(false);
                    break;
                case DiscordIpc.Close:
                    throw new IOException($"Discord closed the connection: {(string?)payload["message"] ?? payload.ToString()}");
                case DiscordIpc.Frame when (string?)payload["evt"] == "ERROR":
                    LogRejected(_logger, (string?)payload["data"]?["message"] ?? payload.ToString());
                    break;
            }
        }
    }

    private async Task Write(Stream stream, int opcode, JObject payload, CancellationToken cancel)
    {
        await _writing.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            await DiscordIpc.Write(stream, opcode, payload, cancel).ConfigureAwait(false);
        }
        finally
        {
            _writing.Release();
        }
    }

    [LoggerMessage(EventId = 7001, Level = LogLevel.Information, Message = "Discord Rich Presence connected (user {User})")]
    private static partial void LogConnected(ILogger logger, string user);

    [LoggerMessage(EventId = 7002, Level = LogLevel.Warning, Message = "Discord refused the Rich Presence handshake: {Reason} (check the application id)")]
    private static partial void LogRefused(ILogger logger, string reason);

    [LoggerMessage(EventId = 7003, Level = LogLevel.Warning, Message = "Discord rejected an activity: {Reason}")]
    private static partial void LogRejected(ILogger logger, string reason);

    [LoggerMessage(EventId = 7004, Level = LogLevel.Debug, Message = "Discord Rich Presence disconnected: {Reason}")]
    private static partial void LogLost(ILogger logger, string reason);
}
