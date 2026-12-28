// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Build;
using Borealise.Engine.Runtime;
using Borealise.Engine.Versioning;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Editor.Services;

/// <summary>What <see cref="AndroidPublisher"/> does to the computer, so that its tests need neither Android's tools nor a build.</summary>
public sealed record AndroidPublishWork(
    Func<CancellationToken, Task<IReadOnlyList<string>>> Missing,
    Func<Action<string>, CancellationToken, Task<string?>> Install,
    Func<CancellationToken, Task<BuildResult>> Build)
{
    public static AndroidPublishWork For(GameProject project, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(project);
        var engine = EngineLocation.FindRoot();
        return new AndroidPublishWork(
            stop => AndroidTools.MissingAsync(engine, stop),
            (progress, stop) => AndroidTools.InstallAsync(engine, progress, stop),
            stop => new GameBuilder(logger).BuildAsync(project.ProjectFile, new BuildOptions
            {
                Profile = project.BuildProfiles.FirstOrDefault(AndroidExport.IsAndroid)?.Name, // the project's own, if it has one
                Configuration = "Release",
                Target = AndroidExport.Target,
                OutputDirectory = project.ResolveProjectFile(Path.Combine("Builds", "android")),
            }, stop));
    }
}

/// <summary>"Publish for Android": from a project to the APK that a phone installs.</summary>
public sealed class AndroidPublisher(GameProject project, Action<IEnumerable<BuildDiagnostic>> report, Action<string> ready, Func<AndroidPublishWork> work) : GamePublisher(project, "Android", report, ready)
{
    private string? _apk;

    public override string File => _apk ?? Project.ResolveProjectFile(Path.Combine("Builds", "android"));

    protected override async Task<PublishState> WorkAsync(bool install, CancellationToken cancellationToken)
    {
        var steps = work();
        if (install)
        {
            if (await steps.Install(line => State = new(PublishStep.Installing, line), cancellationToken).ConfigureAwait(false) is { } failed)
            {
                return new(PublishStep.Failed, $"The tools could not be installed.\n{failed}\n\nYou can try it yourself in a terminal, then publish again:", "brls tools android --accept-licenses");
            }
        }
        else if (await steps.Missing(cancellationToken).ConfigureAwait(false) is { Count: > 0 } missing)
        {
            return new(PublishStep.NeedsTools, $"Android builds need {string.Join(" and ", missing)}. Everything together takes {AndroidTools.Size} on the disk and is installed once.\n\nGoogle asks you to agree to its licences first: {AndroidTools.Licenses}");
        }

        State = new(PublishStep.Building, "Building the APK. The first time takes a few minutes.");
        var result = await steps.Build(cancellationToken).ConfigureAwait(false);
        Report(result.Diagnostics);
        cancellationToken.ThrowIfCancellationRequested();
        if (!result.Succeeded || result.Executable is not { } apk)
        {
            return Failed(result);
        }

        _apk = apk;
        var bundle = Path.ChangeExtension(apk, ".aab");
        return new(PublishStep.Done, $"{WebZip.Megabytes(new FileInfo(apk).Length)}.{(Project.Android.GooglePlay && System.IO.File.Exists(bundle) ? $"\nFor Google Play: {bundle}" : "")}");
    }
}
