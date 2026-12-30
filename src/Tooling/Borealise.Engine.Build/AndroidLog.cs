// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;

namespace Borealise.Engine.Build;

/// <summary>Passes on the log of a game that runs on a phone, line by line, until it ends there or the phone is gone.</summary>
public sealed class AndroidLog : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Process? _logcat;

    /// <param name="since">The phone's clock when it was started (<see cref="AndroidDebugBridge.StartAsync"/>).</param>
    /// <param name="heard">Told each line with its level (V, D, I, W, E, F), on any thread.</param>
    /// <param name="read">Starts the program that reads the log; null for adb's own. Tests give none.</param>
    public AndroidLog(AndroidDebugBridge adb, AndroidDevice device, string applicationId, string since, Action<char, string> heard, Func<IReadOnlyList<string>, Process?>? read = null, TimeSpan? asks = null)
    {
        ArgumentNullException.ThrowIfNull(adb);
        ArgumentNullException.ThrowIfNull(heard);
        _logcat = (read ?? Start)(AndroidDebugBridge.LogArguments(device, since));
        if (_logcat is { } logcat)
        {
            logcat.OutputDataReceived += (_, e) =>
            {
                if (e.Data is { } line && AndroidDebugBridge.ParseLog(line) is var (level, text) && !_stop.IsCancellationRequested)
                {
                    heard(level, text);
                }
            };
            logcat.BeginOutputReadLine();
        }

        Ended = WatchAsync(adb, device, applicationId, asks ?? TimeSpan.FromSeconds(2), _stop.Token);
    }

    /// <summary>Done when the game is over, with how in words. Cancelled by <see cref="Dispose"/>.</summary>
    public Task<string> Ended { get; }

    public void Dispose()
    {
        _stop.Cancel();
        if (_logcat is { } logcat)
        {
            if (!logcat.HasExited)
            {
                logcat.Kill(entireProcessTree: true);
            }

            logcat.Dispose();
        }
    }

    private static async Task<string> WatchAsync(AndroidDebugBridge adb, AndroidDevice device, string applicationId, TimeSpan asks, CancellationToken cancellationToken)
    {
        var missed = 0;
        while (true)
        {
            await Task.Delay(asks, cancellationToken).ConfigureAwait(false);
            switch (await adb.IsRunningAsync(device, applicationId, cancellationToken).ConfigureAwait(false))
            {
                case true:
                    missed = 0;
                    break;
                case false:
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(500, asks.TotalMilliseconds)), cancellationToken).ConfigureAwait(false); // its last lines are on the way
                    return $"The game ended on {device.Model}.";
                case null when ++missed >= 3:
                    return $"{device.Model} is not connected any more. The game goes on there.";
            }
        }
    }

    private static Process? Start(IReadOnlyList<string> arguments) =>
        Process.Start(new ProcessStartInfo(AndroidTools.Adb, arguments) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = System.Text.Encoding.UTF8 });
}
