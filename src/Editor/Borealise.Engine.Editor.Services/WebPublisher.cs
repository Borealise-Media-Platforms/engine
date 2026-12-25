// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Diagnostics;
using Borealise.Engine.Build;
using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;
using Borealise.Engine.Versioning;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Editor.Services;

public enum WebPublishStep
{
    Idle,
    Looking,

    /// <summary>The WebAssembly tools are missing and can be installed from here: the user is asked.</summary>
    NeedsTools,
    Installing,
    Building,
    Packing,
    Done,
    Failed,

    /// <summary>This project cannot run in a browser: trying again would not help.</summary>
    Impossible,
}

/// <param name="Text">What is going on, or went wrong, for the user.</param>
/// <param name="Command">What to run in a terminal instead, when the editor cannot do it.</param>
public sealed record WebPublishState(WebPublishStep Step, string? Text = null, string? Command = null);

/// <summary>What <see cref="WebPublisher"/> does to the computer, so that its tests need neither .NET's tools nor a build.</summary>
public sealed record WebPublishWork(
    Func<string?> MissingOnSystem,
    Func<CancellationToken, Task<bool?>> HasTools,
    Func<bool> MayInstall,
    Func<Action<string>, CancellationToken, Task<string?>> Install,
    Func<CancellationToken, Task<BuildResult>> Build)
{
    public static WebPublishWork For(GameProject project, string site, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(project);
        var engine = EngineLocation.FindRoot();
        return new WebPublishWork(
            () => OperatingSystem.IsLinux() ? WebExport.MissingOnLinux(library => System.Runtime.InteropServices.NativeLibrary.TryLoad(library, out _), Environment.GetEnvironmentVariable("PATH") ?? "") : null,
            stop => WebTools.InstalledAsync(engine, stop),
            () => WebTools.MayInstall(DotnetProgram.Path),
            (progress, stop) => WebTools.InstallAsync(engine, progress, stop),
            stop => new GameBuilder(logger).BuildAsync(project.ProjectFile, new BuildOptions
            {
                // The project's own browser profile if it has one, for its name and compression; else its release.
                Profile = project.BuildProfiles.FirstOrDefault(WebExport.IsWeb)?.Name,
                Configuration = "Release",
                Target = WebExport.Target,
                OutputDirectory = site,
            }, stop));
    }
}

/// <summary>
/// "Publish for the Browser": from a 2D project to the ZIP a game site takes, in the background. The window that shows it
/// reads <see cref="State"/>; diagnostics go to the Console.
/// </summary>
/// <param name="ready">Told the finished ZIP, for whoever closed the window.</param>
public sealed class WebPublisher(GameProject project, Action<IEnumerable<BuildDiagnostic>> report, Action<string> ready, Func<WebPublishWork> work) : IDisposable
{
    private readonly Stopwatch _clock = new();
    private volatile WebPublishState _state = new(WebPublishStep.Idle);
    private CancellationTokenSource? _stop;
    private LocalSite? _site;

    public WebPublishState State => _state;

    public bool IsWorking => State.Step is WebPublishStep.Looking or WebPublishStep.Installing or WebPublishStep.Building or WebPublishStep.Packing;

    /// <summary>Whether work ended (or asks something) that the user has not seen yet: the window was closed meanwhile.</summary>
    public bool HasNews { get; private set; }

    /// <summary>The window shows how it ended.</summary>
    public void Seen() => HasNews = false;

    /// <summary>For the toolbar: "Browser build (12 s)", or null when nothing runs.</summary>
    public string? Status => State.Step switch
    {
        WebPublishStep.Looking or WebPublishStep.Building or WebPublishStep.Packing => $"Browser build ({_clock.Elapsed.TotalSeconds:0} s)",
        WebPublishStep.Installing => $"Installing browser tools ({_clock.Elapsed.TotalSeconds:0} s)",
        _ => null,
    };

    /// <summary>The folder of the site, beside the other builds.</summary>
    public string SiteDirectory => project.ResolveProjectFile(Path.Combine("Builds", "web"));

    public string Zip => project.ResolveProjectFile(Path.Combine("Builds", $"{FileName(project.Name)}-web.zip"));

    /// <summary>The work that runs, for tests and for closing.</summary>
    public Task Working { get; private set; } = Task.CompletedTask;

    public static string FileName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var plain = new string([.. name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-')]).Trim('-');
        return plain.Length == 0 ? "game" : plain;
    }

    /// <summary>Looks what is missing, then builds and packs. A 3D project is told at once: nothing is built.</summary>
    public void Start() => Run(install: false);

    /// <summary>The user's yes to <see cref="WebPublishStep.NeedsTools"/>: installs them, then goes on.</summary>
    public void InstallAndGoOn() => Run(install: true);

    public void Cancel() => _stop?.Cancel();

    /// <summary>The address to play the last build at, on this computer; the server ends with the editor.</summary>
    /// <exception cref="System.Net.HttpListenerException">No port could be opened.</exception>
    public Uri Try() => (_site ??= LocalSite.Start(SiteDirectory)).Address;

    /// <summary>Stops the work, with the programs it started, before the editor is gone and nobody would.</summary>
    public void Dispose()
    {
        Cancel();
        Working.Wait(TimeSpan.FromSeconds(5));
        _site?.Dispose();
    }

    private void Run(bool install)
    {
        if (IsWorking)
        {
            return;
        }

        if (project.Profile == ProjectProfile.ThreeD)
        {
            _state = new(WebPublishStep.Impossible, "3D games do not run in the browser yet, only 2D ones: 3D needs Vulkan, which browsers do not have. Build it for Windows or Linux instead.");
            return;
        }

        _stop?.Dispose();
        _stop = new CancellationTokenSource();
        _clock.Restart();
        _state = new(install ? WebPublishStep.Installing : WebPublishStep.Looking, install ? "Starting..." : "Looking for the tools...");
        var stop = _stop.Token;
        Working = Task.Run(async () =>
        {
            try
            {
                var end = await WorkAsync(work(), install, stop).ConfigureAwait(false);
                HasNews = true; // first: once the step says it ended, somebody may ask
                _state = end;
                if (end.Step == WebPublishStep.Done)
                {
                    ready(Zip);
                }
            }
            catch (OperationCanceledException)
            {
                _state = new(WebPublishStep.Idle, "Stopped.");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                report([BuildDiagnostic.Error("BRLB400", $"Publishing for the browser failed: {ex}")]);
                HasNews = true;
                _state = new(WebPublishStep.Failed, ex.Message);
            }
        }, CancellationToken.None);
    }

    private async Task<WebPublishState> WorkAsync(WebPublishWork steps, bool install, CancellationToken stop)
    {
        if (steps.MissingOnSystem() is { } missing) // before a download of a gigabyte that would not help yet
        {
            return new(WebPublishStep.Failed, missing);
        }

        var command = WebTools.Command(DotnetProgram.Path, OperatingSystem.IsWindows());
        if (install)
        {
            if (await steps.Install(line => _state = new(WebPublishStep.Installing, line), stop).ConfigureAwait(false) is { } failed)
            {
                return new(WebPublishStep.Failed, $"The tools could not be installed. .NET said:\n{failed}\n\nYou can try it yourself in a terminal{(OperatingSystem.IsWindows() ? " opened as administrator" : "")}, then publish again:", command);
            }
        }
        else if (await steps.HasTools(stop).ConfigureAwait(false) == false)
        {
            return ToolsMissing(steps, command);
        }

        _state = new(WebPublishStep.Building, "Building the game. The first time takes a few minutes.");
        var result = await steps.Build(stop).ConfigureAwait(false);
        // IL2104: the trimmer's notes on the engine's and .NET's libraries, the same for every game and nothing its maker could change.
        report(result.Diagnostics.Where(d => d.Severity != BuildSeverity.Warning || !d.ToString().Contains("IL2104", StringComparison.Ordinal)));
        stop.ThrowIfCancellationRequested();
        if (!install && result.Diagnostics.Any(d => d.Code == "BRLB416"))
        {
            return ToolsMissing(steps, command); // .NET did not say so when it was asked
        }

        if (!result.Succeeded)
        {
            return new(WebPublishStep.Failed, $"{result.Diagnostics.FirstOrDefault(d => d.Severity == BuildSeverity.Error)?.Message ?? "The build failed."}\n\nEverything the build said is in the Console.");
        }

        _state = new(WebPublishStep.Packing, "Packing the ZIP...");
        var files = WebZip.Files(SiteDirectory);
        WebZip.Write(files, Zip, stop);
        var problems = WebZip.Problems(files);
        var size = $"{files.Count} files, {WebZip.Megabytes(new FileInfo(Zip).Length)} to upload, {WebZip.Megabytes(files.Sum(f => f.Bytes))} unpacked.";
        return new(WebPublishStep.Done, problems.Count == 0 ? size : $"{size}\nitch.io will not take it like this:\n{string.Join('\n', problems)}");
    }

    private static WebPublishState ToolsMissing(WebPublishWork steps, string command) => steps.MayInstall()
        ? new(WebPublishStep.NeedsTools, $"Browser games need Microsoft's WebAssembly tools for .NET. They take {WebTools.Size} on the disk and are installed once. Install them now?")
        : new(WebPublishStep.Failed, $"Browser games need Microsoft's WebAssembly tools for .NET ({WebTools.Size}, once). Your .NET belongs to the system, so the editor may not add them. Run this in a terminal, then publish again:", command);
}
