// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

namespace Borealise.Engine.BuildServer;

/// <summary>
/// Runs one build: checks out the engine's branch and the game's commit, builds the engine's CLI once, builds each
/// profile with its <c>brls build</c>, zips its output to <c>&lt;profile&gt;.zip</c> and runs its hook. The hook runs in the game's
/// checkout with <c>BRLS_BUILD_ID</c>, <c>BRLS_BUILD_REF</c>, <c>BRLS_BUILD_COMMIT</c>, <c>BRLS_BUILD_PROFILE</c>,
/// <c>BRLS_BUILD_OUTPUT</c> (the game as built), <c>BRLS_BUILD_PACKAGE</c> (the zip), <c>BRLS_BUILD_REPORT</c> and
/// <c>BRLS_BUILD_VERSION</c>. Everything goes to the build's <c>log.txt</c>.
/// </summary>
public sealed class BuildRunner(BuildServerOptions options, BuildStore store, Workspace workspace, IProcessRunner runner, TimeProvider time)
{
    /// <summary>Runs <paramref name="job"/>; <paramref name="checkedOut"/> is called once its game commit is known.</summary>
    public async Task RunAsync(BuildJob job, Func<Task>? checkedOut, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        var folder = store.Folder(job.Id);
        Directory.CreateDirectory(folder);
        await using var log = new StreamWriter(Path.Combine(folder, "log.txt"), append: true) { AutoFlush = true };
        job.State = BuildState.Running;
        job.StartedAt = time.GetUtcNow();
        store.Save(job);
        await log.WriteLineAsync($"Build {job.Id}: {job.Trigger} at {job.Ref} ({job.Reason})".AsMemory(), cancellationToken).ConfigureAwait(false);

        job.EngineCommit = await workspace.CheckoutAsync(options.Engine, $"origin/{options.Engine.Branch}", log, cancellationToken).ConfigureAwait(false);
        job.GameCommit = job.EngineCommit is null ? null
            : await workspace.CheckoutAsync(options.Game, job.RequestedCommit ?? Workspace.Target(job.Ref), log, cancellationToken).ConfigureAwait(false);
        if (job.GameCommit is null)
        {
            Finish(job, "The checkout failed; see the log.");
            return;
        }

        if (checkedOut is not null)
        {
            await checkedOut().ConfigureAwait(false);
        }

        // The engine's version from its commit alone (reproducible: fixed time and number, derived build id), so its
        // assemblies only change, and compile again, when the engine does: not with every build of the game.
        Dictionary<string, string> engineVersion = await workspace.CommitTimeAsync(workspace.Engine, cancellationToken).ConfigureAwait(false) is { } committed
            ? new() { ["BRLS_REPRODUCIBLE"] = "true", ["SOURCE_DATE_EPOCH"] = committed.ToString(System.Globalization.CultureInfo.InvariantCulture), ["BRLS_BUILD_NUMBER"] = "1" }
            : [];

        // The engine's CLI, built once for every profile (dotnet run would check and start it again for each).
        var cli = Path.Combine(Path.GetFullPath(options.Workspace), "cli");
        List<string> tool = ["build", Path.Combine(workspace.Engine, "src", "Tooling", "Borealise.Engine.CLI", "Borealise.Engine.CLI.csproj"), "-c", "Release", "-o", cli, "-nologo", "-v:q"];
        if (await runner.RunAsync(new Command("dotnet", tool, workspace.Sources, new Dictionary<string, string>(), "dotnet " + string.Join(' ', tool)), log, cancellationToken).ConfigureAwait(false) != 0)
        {
            Finish(job, "The engine's CLI did not build; see the log.");
            return;
        }

        var trigger = options.Triggers.First(t => t.Name == job.Trigger);
        foreach (var result in job.Profiles)
        {
            if (trigger.StopOnFailure && job.Profiles.Any(p => p.State == BuildState.Failed))
            {
                result.State = BuildState.Failed;
                await log.WriteLineAsync($"{result.Profile}: not built, a profile before it failed.".AsMemory(), cancellationToken).ConfigureAwait(false);
                store.Save(job);
                continue;
            }

            var profile = trigger.Profiles.First(p => p.Profile == result.Profile);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(options.ProfileTimeout);
            var clock = Stopwatch.StartNew();
            result.State = BuildState.Running;
            store.Save(job);
            try
            {
                result.State = await BuildAsync(job, profile, result, folder, Path.Combine(cli, "brls.dll"), engineVersion, log, timeout.Token).ConfigureAwait(false) ? BuildState.Succeeded : BuildState.Failed;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                await log.WriteLineAsync($"{profile.Profile}: took longer than {options.ProfileTimeout}; stopped.".AsMemory(), cancellationToken).ConfigureAwait(false);
                result.State = BuildState.Failed;
            }

            result.Duration = clock.Elapsed;
            store.Save(job);
        }

        Finish(job, job.Profiles.All(p => p.State == BuildState.Succeeded) ? null : "A profile failed; see the log.");
    }

    private async Task<bool> BuildAsync(BuildJob job, ProfileOptions profile, ProfileResult result, string folder, string cli, Dictionary<string, string> engineVersion, TextWriter log, CancellationToken cancellationToken)
    {
        var output = Path.Combine(folder, "out", profile.Profile);
        if (Directory.Exists(output))
        {
            Directory.Delete(output, recursive: true);
        }

        List<string> arguments = [cli, "build", Path.Combine(workspace.Game, options.Project), "--profile", profile.Profile, "--output", output];
        if (profile.Obfuscate)
        {
            arguments.AddRange(["--obfuscate", "--obfuscate-scheme", profile.ObfuscationScheme ?? "letters"]);
        }

        if (profile.SigningKey is { Length: > 0 } key)
        {
            arguments.AddRange(["--signing-key", key]);
        }

        // The CLI runs from <workspace>/cli, outside the engine's tree, so it is told where the engine is.
        Dictionary<string, string> buildEnvironment = new(engineVersion) { ["BRLS_ENGINE_ROOT"] = workspace.Engine };
        foreach (var (name, value) in profile.Environment)
        {
            buildEnvironment[name] = value; // the profile's own settings win
        }

        if (await runner.RunAsync(new Command("dotnet", arguments, workspace.Sources, buildEnvironment, "dotnet " + string.Join(' ', arguments)), log, cancellationToken).ConfigureAwait(false) != 0)
        {
            await log.WriteLineAsync($"{profile.Profile}: the build failed.".AsMemory(), cancellationToken).ConfigureAwait(false);
            return false;
        }

        var report = output + ".build-report.json";
        result.Version = Version(report);
        result.Package = $"{profile.Profile}.zip";
        var package = Path.Combine(folder, result.Package);
        File.Delete(package);
        await ZipFile.CreateFromDirectoryAsync(output, package, CompressionLevel.SmallestSize, includeBaseDirectory: false, cancellationToken).ConfigureAwait(false);
        try
        {
            if (profile.Hook is not { Length: > 0 } hook)
            {
                return true;
            }

            Dictionary<string, string> environment = new(profile.Environment)
            {
                ["BRLS_BUILD_ID"] = job.Id,
                ["BRLS_BUILD_REF"] = job.Ref,
                ["BRLS_BUILD_COMMIT"] = job.GameCommit!,
                ["BRLS_BUILD_PROFILE"] = profile.Profile,
                ["BRLS_BUILD_OUTPUT"] = output,
                ["BRLS_BUILD_PACKAGE"] = package,
                ["BRLS_BUILD_REPORT"] = report,
                ["BRLS_BUILD_VERSION"] = result.Version ?? "",
            };
            var shell = OperatingSystem.IsWindows() ? new Command("cmd", ["/c", hook], workspace.Game, environment, hook) : new Command("bash", ["-c", hook], workspace.Game, environment, hook);
            if (await runner.RunAsync(shell, log, cancellationToken).ConfigureAwait(false) == 0)
            {
                return true;
            }

            await log.WriteLineAsync($"{profile.Profile}: the hook failed.".AsMemory(), cancellationToken).ConfigureAwait(false);
            return false;
        }
        finally
        {
            Directory.Delete(output, recursive: true); // the package keeps it
            File.Delete(report);
        }
    }

    /// <summary>The game's version from its build report; null when the report lacks it.</summary>
    internal static string? Version(string report)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(report));
            return json.RootElement.TryGetProperty("engine", out var engine) && engine.TryGetProperty("fileVersion", out var version) ? version.GetString() : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    private void Finish(BuildJob job, string? error)
    {
        job.Error = error;
        job.State = error is null ? BuildState.Succeeded : BuildState.Failed;
        job.FinishedAt = time.GetUtcNow();
        store.Save(job);
        var output = Path.Combine(store.Folder(job.Id), "out");
        if (Directory.Exists(output))
        {
            Directory.Delete(output, recursive: true);
        }
    }
}
