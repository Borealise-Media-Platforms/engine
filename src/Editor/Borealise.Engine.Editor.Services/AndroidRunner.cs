// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;
using Borealise.Engine.Build;
using Borealise.Engine.Runtime;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Editor.Services;

/// <summary>What <see cref="AndroidRunner"/> does to the computer and the phone, so that its tests need neither.</summary>
/// <param name="ReadLog">Starts the program that reads the phone's log; null for adb.</param>
public sealed record AndroidRunWork(
    Func<CancellationToken, Task<IReadOnlyList<string>>> Missing,
    Func<Action<string>, CancellationToken, Task<string?>> Install,
    AndroidDebugBridge Adb,
    Func<Action<BuildStage>, Func<AndroidTrial, CancellationToken, Task<BuildResult>>> Build,
    Func<IReadOnlyList<string>, Process?>? ReadLog = null)
{
    public static AndroidRunWork For(GameProject project, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(project);
        var engine = EngineLocation.FindRoot();
        return new AndroidRunWork(
            stop => AndroidTools.MissingAsync(engine, stop),
            (progress, stop) => AndroidTools.InstallAsync(engine, progress, stop),
            AndroidDebugBridge.OfTools(),
            progress => AndroidTrialRun.Building(project, logger, progress));
    }
}

/// <summary>
/// "Run on a Phone": puts the project on a phone that is connected, starts it and passes its log to the Console until it ends. The phone used
/// last is remembered for the project.
/// </summary>
/// <param name="heard">Told each line of the game's log on the phone, on any thread.</param>
public sealed class AndroidRunner(GameProject project, Action<IEnumerable<BuildDiagnostic>> report, Action<string> ready, Action<LogLevel, string> heard, Func<AndroidRunWork> work)
    : GamePublisher(project, "Phone", report, ready)
{
    private readonly string _memory = project.ResolveProjectFile(Path.Combine("Library", "phone.txt"));
    private AndroidRunWork? _work;
    private AndroidLog? _log;
    private AndroidDevice? _on;
    private bool _remove;
    private Task _asking = Task.CompletedTask;
    private volatile IReadOnlyList<AndroidDevice> _devices = [];
    private volatile string? _note;

    private AndroidRunWork Work => _work ??= work();

    /// <summary>The phones as they were at the last <see cref="Look"/>.</summary>
    public IReadOnlyList<AndroidDevice> Devices => _devices;

    /// <summary>What to do about the phones: how to connect one, or what went wrong with it; null when there is one to use.</summary>
    public string? Note => _note;

    /// <summary>The phone to use, by adb's name for it; null for the first.</summary>
    public string? Serial { get; private set; } = Remembered(project)?.Serial;

    /// <summary>What the phone used last is called, for the menu; null before the first.</summary>
    public string? LastName { get; private set; } = Remembered(project)?.Name;

    /// <summary>The phone the game runs on now; null when it does not.</summary>
    public AndroidDevice? RunsOn => _on;

    /// <summary>The phone has the game from another computer or a newer one: only removing that, with its saves, helps (<see cref="RemoveAndRun"/>).</summary>
    public bool MayRemove { get; private set; }

    /// <summary>The APK.</summary>
    public override string File => _apk ?? AndroidTrialRun.OutputDirectory(Project);

    private string? _apk;

    public void Choose(AndroidDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        Serial = device.Serial;
    }

    /// <summary>Asks which phones are there, in the background. While it still asks, nothing happens.</summary>
    public Task Look() => Ask(_ => Task.FromResult<string?>(null));

    /// <summary>Pairs a phone over Wi-Fi, with the address and the code it shows.</summary>
    public Task Pair(string address, string code) => Ask(async stop =>
    {
        await Work.Adb.PairAsync(address, code, stop).ConfigureAwait(false);
        return "Paired. Now connect to the address under \"IP address & Port\" on the phone's Wireless debugging screen.";
    });

    public Task Connect(string address) => Ask(async stop =>
    {
        await Work.Adb.ConnectAsync(address, stop).ConfigureAwait(false);
        return null;
    });

    /// <summary>Like <see cref="GamePublisher.Start"/>, after removing the game that is on the phone. Only after the user agreed to lose its saves.</summary>
    public void RemoveAndRun()
    {
        _remove = true;
        Start();
    }

    /// <summary>Ends the game on the phone.</summary>
    public async Task StopGameAsync()
    {
        if (_on is not { } device)
        {
            return;
        }

        CloseLog();
        try
        {
            await Work.Adb.StopAsync(device, AndroidTrial.ApplicationId(Project), CancellationToken.None).ConfigureAwait(false);
            State = new(PublishStep.Idle, "Stopped.");
        }
        catch (AndroidDeviceException ex)
        {
            State = new(PublishStep.Failed, ex.Message);
        }
    }

    protected override async Task<PublishState> WorkAsync(bool install, CancellationToken cancellationToken)
    {
        (var remove, _remove, MayRemove) = (_remove, false, false);
        if (install)
        {
            if (await Work.Install(line => State = new(PublishStep.Installing, line), cancellationToken).ConfigureAwait(false) is { } failed)
            {
                return new(PublishStep.Failed, $"The tools could not be installed.\n{failed}\n\nYou can try it yourself in a terminal, then run the game again:", "brls tools android --accept-licenses");
            }
        }
        else if (await Work.Missing(cancellationToken).ConfigureAwait(false) is { Count: > 0 } missing)
        {
            return new(PublishStep.NeedsTools, $"Running on a phone needs {string.Join(" and ", missing)}. Everything together takes {AndroidTools.Size} on the disk and is installed once.\n\nGoogle asks you to agree to its licences first: {AndroidTools.Licenses}");
        }

        try
        {
            _devices = await Work.Adb.ListAsync(cancellationToken).ConfigureAwait(false);
            var device = AndroidDebugBridge.Choose(_devices, Serial); // before the minutes of building
            CloseLog();
            var said = "Building the game. The first time takes a few minutes, later only what changed is sent.";
            State = new(PublishStep.Building, said);
            var trial = new AndroidTrialRun(Work.Adb, Project, Work.Build(stage => State = new(PublishStep.Building, $"{said}\n{stage.Name()}...")));
            var (build, since) = await trial.RunAsync(device, remove, step => State = new(PublishStep.Building, $"{device}\n{step}..."), cancellationToken).ConfigureAwait(false);
            Report(build.Diagnostics);
            if (!build.Succeeded || build.Executable is not { } apk)
            {
                return Failed(build);
            }

            _apk = apk;
            Remember(device);
            var log = new AndroidLog(Work.Adb, device, trial.ApplicationId, since, (level, text) => heard(LevelOf(level), text), Work.ReadLog);
            (_log, _on) = (log, device);
            _ = WatchAsync(log);
            return new(PublishStep.Done, $"The game runs on {device.Model}. Its log is in the Console.");
        }
        catch (AndroidDeviceException ex)
        {
            MayRemove = ex.Trouble is AndroidTrouble.OtherKey or AndroidTrouble.Newer;
            return new(PublishStep.Failed, ex.Message);
        }
    }

    /// <summary>The game goes on at the phone when the editor closes: somebody may be playing.</summary>
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            CloseLog();
        }
    }

    private static LogLevel LevelOf(char level) => level switch
    {
        'E' or 'F' or 'A' => LogLevel.Error,
        'W' => LogLevel.Warning,
        'I' => LogLevel.Information,
        _ => LogLevel.Debug,
    };

    private static (string Serial, string Name)? Remembered(GameProject project)
    {
        var file = project.ResolveProjectFile(Path.Combine("Library", "phone.txt"));
        return System.IO.File.Exists(file) && System.IO.File.ReadAllLines(file) is [{ Length: > 0 } serial, var name, ..] ? (serial, name) : null;
    }

    private void Remember(AndroidDevice device)
    {
        (Serial, LastName) = (device.Serial, device.Model);
        Directory.CreateDirectory(Path.GetDirectoryName(_memory)!);
        System.IO.File.WriteAllLines(_memory, [device.Serial, device.Model]);
    }

    private void CloseLog()
    {
        var log = _log;
        (_log, _on) = (null, null);
        log?.Dispose();
    }

    private async Task WatchAsync(AndroidLog log)
    {
        try
        {
            var end = await log.Ended.ConfigureAwait(false);
            if (ReferenceEquals(log, _log))
            {
                CloseLog();
                heard(LogLevel.Information, end);
                State = new(PublishStep.Idle, end);
            }
        }
        catch (OperationCanceledException)
        {
            // Closed from here: whoever did it says so.
        }
    }

    private Task Ask(Func<CancellationToken, Task<string?>> first)
    {
        if (!_asking.IsCompleted)
        {
            return _asking;
        }

        return _asking = Task.Run(async () =>
        {
            try
            {
                if (Work.ReadLog is null && !System.IO.File.Exists(AndroidTools.Adb))
                {
                    _note = "The first run gets Android's tools, after asking.";
                    return;
                }

                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                var said = await first(stop.Token).ConfigureAwait(false);
                var devices = await Work.Adb.ListAsync(stop.Token).ConfigureAwait(false);
                _devices = devices;
                _note = said;
                if (said is null)
                {
                    AndroidDebugBridge.Choose(devices, Serial);
                }
            }
            catch (AndroidDeviceException ex)
            {
                _note = ex.Message;
            }
            catch (OperationCanceledException)
            {
                _note = "The phone does not answer.";
            }
        });
    }
}
