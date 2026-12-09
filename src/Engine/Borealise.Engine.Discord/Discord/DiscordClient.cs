// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Discord.Sdk;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Discord;

/// <summary>
/// The Discord Social SDK's client for one game: Rich Presence and invitations through the Discord app on the same
/// machine (no sign-in needed), and, once the player signs in with Discord (<see cref="AuthorizeAsync"/>), their
/// friends. Single-threaded: call <see cref="Update"/> every frame from the game thread, which is where the SDK's
/// callbacks, <see cref="JoinRequested"/> and the tasks' continuations run. Without Discord nothing happens.
/// </summary>
public sealed partial class DiscordClient : IDisposable
{
    private readonly Client _client = new();
    private readonly ulong _application;
    private readonly ILogger _log;
    private readonly TimeSpan _interval;
    private DiscordActivity? _wanted;
    private bool _dirty;
    private DateTime _nextSend;

    /// <param name="applicationId">The Discord application's id (client id).</param>
    /// <param name="launchCommand">How Discord starts the game for a friend who joins while it is closed; null leaves it as registered.</param>
    public DiscordClient(ulong applicationId, ILogger log, string? launchCommand = null)
        : this(applicationId, log, launchCommand, TimeSpan.FromSeconds(4))
    {
    }

    internal DiscordClient(ulong applicationId, ILogger log, string? launchCommand, TimeSpan interval)
    {
        (_application, _log, _interval) = (applicationId, log, interval);
        NativeMethods.UnhandledException += OnCallbackFailed;
        _client.SetApplicationId(applicationId);
        _client.SetActivityJoinCallback(secret => JoinRequested?.Invoke(secret));
        _client.SetStatusChangedCallback(OnStatus);
        if (launchCommand is not null && !_client.RegisterLaunchCommand(applicationId, launchCommand))
        {
            Log.LaunchNotRegistered(_log);
        }
    }

    /// <summary>A friend accepted an invitation, or the player's "Ask to join" was accepted: the join secret of the activity joined.</summary>
    public event Action<string>? JoinRequested;

    /// <summary>The activity to show; null clears it. Sent once changed, at most every 4 seconds (Discord's limit is 5 in 20).</summary>
    public void Set(DiscordActivity? activity)
    {
        if (activity != _wanted)
        {
            (_wanted, _dirty) = (activity, true);
        }
    }

    /// <summary>Runs the SDK's callbacks and sends a changed activity; call it every frame.</summary>
    public void Update()
    {
        NativeMethods.Discord_RunCallbacks();
        if (!_dirty || DateTime.UtcNow < _nextSend)
        {
            return;
        }

        (_dirty, _nextSend) = (false, DateTime.UtcNow + _interval);
        if (_wanted is null)
        {
            _client.ClearRichPresence();
            return;
        }

        using var activity = _wanted.ToSdk();
        _client.UpdateRichPresence(activity, result =>
        {
            using (result)
            {
                if (!result.Successful())
                {
                    var error = result.Error();
                    Log.ActivityRejected(_log, error); // Discord not running ends here too
                }
            }
        });
    }

    public void Dispose()
    {
        NativeMethods.UnhandledException -= OnCallbackFailed;
        _client.ClearRichPresence();
        _client.Dispose();
    }

    private void OnStatus(Client.Status status, Client.Error error, int detail)
    {
        if (error != Client.Error.None)
        {
            Log.StatusError(_log, Client.StatusToString(status), Client.ErrorToString(error), detail);
        }
    }

    private void OnCallbackFailed(Exception exception) => Log.CallbackFailed(_log, exception);

    private static partial class Log
    {
        [LoggerMessage(EventId = 7001, Level = LogLevel.Warning, Message = "Discord did not take the launch command; joining from Discord needs the game running")]
        public static partial void LaunchNotRegistered(ILogger logger);

        [LoggerMessage(EventId = 7002, Level = LogLevel.Debug, Message = "Discord did not show the activity: {Error}")]
        public static partial void ActivityRejected(ILogger logger, string error);

        [LoggerMessage(EventId = 7003, Level = LogLevel.Warning, Message = "Discord connection {Status}: {Error} ({Detail})")]
        public static partial void StatusError(ILogger logger, string status, string error, int detail);

        [LoggerMessage(EventId = 7004, Level = LogLevel.Error, Message = "A Discord callback failed")]
        public static partial void CallbackFailed(ILogger logger, Exception exception);
    }
}
