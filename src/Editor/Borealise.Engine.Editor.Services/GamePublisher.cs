// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Diagnostics;
using Borealise.Engine.Build;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Editor.Services;

public enum PublishStep
{
    Idle,
    Looking,

    /// <summary>The tools are missing and can be installed from here: the user is asked.</summary>
    NeedsTools,
    Installing,
    Building,
    Packing,
    Done,
    Failed,

    /// <summary>This project cannot run there: trying again would not help.</summary>
    Impossible,
}

/// <param name="Text">What is going on, or went wrong, for the user.</param>
/// <param name="Command">What to run in a terminal instead, when the editor cannot do it.</param>
public sealed record PublishState(PublishStep Step, string? Text = null, string? Command = null);

/// <summary>
/// Makes a project into what is given to players somewhere else than on this computer, in the background: a browser's ZIP or
/// Android's APK, with the tools it needs. The window that shows it reads <see cref="State"/>; diagnostics go to the Console.
/// </summary>
/// <param name="place">"Browser", "Android": what the toolbar calls it.</param>
/// <param name="ready">Told the finished file, for whoever closed the window.</param>
public abstract class GamePublisher(GameProject project, string place, Action<IEnumerable<BuildDiagnostic>> report, Action<string> ready) : IDisposable
{
    private readonly Stopwatch _clock = new();
    private volatile PublishState _state = new(PublishStep.Idle);
    private CancellationTokenSource? _stop;

    public PublishState State
    {
        get => _state;
        protected set => _state = value;
    }

    public bool IsWorking => State.Step is PublishStep.Looking or PublishStep.Installing or PublishStep.Building or PublishStep.Packing;

    /// <summary>Whether work ended (or asks something) that the user has not seen yet: the window was closed meanwhile.</summary>
    public bool HasNews { get; private set; }

    /// <summary>For the toolbar: "Browser build (12 s)", or null when nothing runs.</summary>
    public string? Status => State.Step switch
    {
        PublishStep.Looking or PublishStep.Building or PublishStep.Packing => $"{place} build ({_clock.Elapsed.TotalSeconds:0} s)",
        PublishStep.Installing => $"Installing {place} tools ({_clock.Elapsed.TotalSeconds:0} s)",
        _ => null,
    };

    /// <summary>The finished file.</summary>
    public abstract string File { get; }

    /// <summary>The work that runs, for tests and for closing.</summary>
    public Task Working { get; private set; } = Task.CompletedTask;

    protected GameProject Project => project;

    /// <summary>The project's name as a file's.</summary>
    public static string FileName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var plain = new string([.. name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-')]).Trim('-');
        return plain.Length == 0 ? "game" : plain;
    }

    /// <summary>The window shows how it ended.</summary>
    public void Seen() => HasNews = false;

    /// <summary>Looks what is missing, then builds and packs.</summary>
    public void Start() => Run(install: false);

    /// <summary>The user's yes to <see cref="PublishStep.NeedsTools"/>: installs them, then goes on.</summary>
    public void InstallAndGoOn() => Run(install: true);

    public void Cancel() => _stop?.Cancel();

    /// <summary>Stops the work, with the programs it started, before the editor is gone and nobody would.</summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            Cancel();
            Working.Wait(TimeSpan.FromSeconds(5));
            _stop?.Dispose();
            _stop = null;
        }
    }

    /// <summary>Why this project cannot go there at all, told before anything is built; null when it can.</summary>
    protected virtual string? Impossible() => null;

    protected abstract Task<PublishState> WorkAsync(bool install, CancellationToken cancellationToken);

    protected void Report(IEnumerable<BuildDiagnostic> diagnostics) => report(diagnostics);

    /// <summary>How a build that failed is told.</summary>
    protected static PublishState Failed(BuildResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new(PublishStep.Failed, $"{result.Diagnostics.FirstOrDefault(d => d.Severity == BuildSeverity.Error)?.Message ?? "The build failed."}\n\nEverything the build said is in the Console.");
    }

    private void Run(bool install)
    {
        if (IsWorking)
        {
            return;
        }

        if (Impossible() is { } why)
        {
            State = new(PublishStep.Impossible, why);
            return;
        }

        _stop?.Dispose();
        _stop = new CancellationTokenSource();
        _clock.Restart();
        State = new(install ? PublishStep.Installing : PublishStep.Looking, install ? "Starting..." : "Looking for the tools...");
        var stop = _stop.Token;
        Working = Task.Run(async () =>
        {
            try
            {
                var end = await WorkAsync(install, stop).ConfigureAwait(false);
                HasNews = true; // first: once the step says it ended, somebody may ask
                State = end;
                if (end.Step == PublishStep.Done)
                {
                    ready(File);
                }
            }
            catch (OperationCanceledException)
            {
                State = new(PublishStep.Idle, "Stopped.");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                report([BuildDiagnostic.Error("BRLB400", $"Publishing failed ({place}): {ex}")]);
                HasNews = true;
                State = new(PublishStep.Failed, ex.Message);
            }
        }, CancellationToken.None);
    }
}
