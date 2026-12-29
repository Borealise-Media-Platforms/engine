// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Build;
using Borealise.Engine.Runtime;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.CLI;

/// <summary><c>brls android</c>: the phones that are connected, and a game on one of them with its log here.</summary>
public static class AndroidCommand
{
    public static async Task<int> RunAsync(CommandLine command, TextWriter output, ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        if (!File.Exists(AndroidTools.Adb))
        {
            output.WriteLine("error: Android's tools are not installed. Get them with: brls tools android");
            return Cli.Failed;
        }

        var adb = AndroidDebugBridge.OfTools();
        try
        {
            switch (command.Positional)
            {
                case ["devices"]:
                    var devices = await adb.ListAsync(cancellationToken).ConfigureAwait(false);
                    foreach (var device in devices)
                    {
                        output.WriteLine($"{device.Serial,-28}{device}");
                    }

                    _ = devices.Count == 0 ? AndroidDebugBridge.Choose(devices, null) : null; // says how to connect one
                    return Cli.Ok;
                case ["pair", var address, var code]:
                    await adb.PairAsync(address, code, cancellationToken).ConfigureAwait(false);
                    output.WriteLine("Paired. Now: brls android connect <the address on the phone's Wireless debugging screen>");
                    return Cli.Ok;
                case ["connect", var address]:
                    await adb.ConnectAsync(address, cancellationToken).ConfigureAwait(false);
                    output.WriteLine($"Connected to {address}");
                    return Cli.Ok;
                case ["run", var game]:
                    return await TryAsync(adb, GameProject.Load(game), command, output, loggerFactory, cancellationToken).ConfigureAwait(false);
                default:
                    throw new FormatException("Use: brls android devices | run <project> [--device <serial>] [--remove] | pair <address> <code> | connect <address>");
            }
        }
        catch (AndroidDeviceException ex)
        {
            output.WriteLine($"error: {ex.Message}{(ex.Trouble is AndroidTrouble.OtherKey or AndroidTrouble.Newer ? "\nTo remove it and go on: add --remove" : "")}");
            return Cli.Failed;
        }
    }

    private static async Task<int> TryAsync(AndroidDebugBridge adb, GameProject project, CommandLine command, TextWriter output, ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        var device = AndroidDebugBridge.Choose(await adb.ListAsync(cancellationToken).ConfigureAwait(false), command.Value("--device"));
        output.WriteLine($"On {device}");
        var trial = new AndroidTrialRun(adb, project, AndroidTrialRun.Building(project, loggerFactory.CreateLogger("Build")));
        var (build, since) = await trial.RunAsync(device, command.Has("--remove"), output.WriteLine, cancellationToken).ConfigureAwait(false);
        foreach (var diagnostic in build.Diagnostics.Where(d => d.Severity != BuildSeverity.Info))
        {
            output.WriteLine(diagnostic);
        }

        if (!build.Succeeded)
        {
            return Cli.Failed;
        }

        output.WriteLine("It runs. Its log follows; Ctrl+C ends the game.");
        using var log = new AndroidLog(adb, device, trial.ApplicationId, since, (_, line) => output.WriteLine(line));
        try
        {
            output.WriteLine(await log.Ended.WaitAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            await adb.StopAsync(device, trial.ApplicationId, CancellationToken.None).ConfigureAwait(false);
        }

        return Cli.Ok;
    }
}
