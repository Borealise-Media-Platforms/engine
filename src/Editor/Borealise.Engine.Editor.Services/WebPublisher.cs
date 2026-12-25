// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Build;
using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;
using Borealise.Engine.Versioning;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Editor.Services;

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

/// <summary>"Publish for the Browser": from a 2D project to the ZIP a game site takes.</summary>
public sealed class WebPublisher(GameProject project, Action<IEnumerable<BuildDiagnostic>> report, Action<string> ready, Func<WebPublishWork> work) : GamePublisher(project, "Browser", report, ready)
{
    private LocalSite? _site;

    /// <summary>The folder of the site, beside the other builds.</summary>
    public string SiteDirectory => Project.ResolveProjectFile(Path.Combine("Builds", "web"));

    public string Zip => Project.ResolveProjectFile(Path.Combine("Builds", $"{FileName(Project.Name)}-web.zip"));

    public override string File => Zip;

    /// <summary>The address to play the last build at, on this computer; the server ends with the editor.</summary>
    /// <exception cref="System.Net.HttpListenerException">No port could be opened.</exception>
    public Uri Try() => (_site ??= LocalSite.Start(SiteDirectory)).Address;

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _site?.Dispose();
        }
    }

    protected override string? Impossible() => Project.Profile == ProjectProfile.ThreeD
        ? "3D games do not run in the browser yet, only 2D ones: 3D needs Vulkan, which browsers do not have. Build it for Windows or Linux instead."
        : null;

    protected override async Task<PublishState> WorkAsync(bool install, CancellationToken cancellationToken)
    {
        var steps = work();
        if (steps.MissingOnSystem() is { } missing) // before a download of a gigabyte that would not help yet
        {
            return new(PublishStep.Failed, missing);
        }

        var command = WebTools.Command(DotnetProgram.Path, OperatingSystem.IsWindows());
        if (install)
        {
            if (await steps.Install(line => State = new(PublishStep.Installing, line), cancellationToken).ConfigureAwait(false) is { } failed)
            {
                return new(PublishStep.Failed, $"The tools could not be installed. .NET said:\n{failed}\n\nYou can try it yourself in a terminal{(OperatingSystem.IsWindows() ? " opened as administrator" : "")}, then publish again:", command);
            }
        }
        else if (await steps.HasTools(cancellationToken).ConfigureAwait(false) == false)
        {
            return ToolsMissing(steps, command);
        }

        State = new(PublishStep.Building, "Building the game. The first time takes a few minutes.");
        var result = await steps.Build(cancellationToken).ConfigureAwait(false);
        // IL2104: the trimmer's notes on the engine's and .NET's libraries, the same for every game and nothing its maker could change.
        Report(result.Diagnostics.Where(d => d.Severity != BuildSeverity.Warning || !d.ToString().Contains("IL2104", StringComparison.Ordinal)));
        cancellationToken.ThrowIfCancellationRequested();
        if (!install && result.Diagnostics.Any(d => d.Code == "BRLB416"))
        {
            return ToolsMissing(steps, command); // .NET did not say so when it was asked
        }

        if (!result.Succeeded)
        {
            return Failed(result);
        }

        State = new(PublishStep.Packing, "Packing the ZIP...");
        var files = WebZip.Files(SiteDirectory);
        WebZip.Write(files, Zip, cancellationToken);
        var problems = WebZip.Problems(files);
        var size = $"{files.Count} files, {WebZip.Megabytes(new FileInfo(Zip).Length)} to upload, {WebZip.Megabytes(files.Sum(f => f.Bytes))} unpacked.";
        return new(PublishStep.Done, problems.Count == 0 ? size : $"{size}\nitch.io will not take it like this:\n{string.Join('\n', problems)}");
    }

    private static PublishState ToolsMissing(WebPublishWork steps, string command) => steps.MayInstall()
        ? new(PublishStep.NeedsTools, $"Browser games need Microsoft's WebAssembly tools for .NET. They take {WebTools.Size} on the disk and are installed once. Install them now?")
        : new(PublishStep.Failed, $"Browser games need Microsoft's WebAssembly tools for .NET ({WebTools.Size}, once). Your .NET belongs to the system, so the editor may not add them. Run this in a terminal, then publish again:", command);
}
