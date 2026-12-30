// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Security.Cryptography;
using System.Text;
using Borealise.Engine.Runtime;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Build;

/// <summary>
/// An app to try a game on one phone: for its processor only, under an id of its own (the released game and its saves stay as they are),
/// signed with this computer's test key and open to adb. The game's packages are not in it: they are sent to the app's folder, so a changed
/// script or scene needs no new app. None of that is in a game that is given away.
/// </summary>
/// <param name="Runtime">.NET's name for the phone's processor (<see cref="AndroidDevice.Runtime"/>).</param>
public sealed record AndroidTrial(string Runtime)
{
    /// <summary>Beside the APK: what it was made from.</summary>
    public const string StampFile = "app.stamp";

    /// <summary>The app's folder the packages go to, as in GameData of the host.</summary>
    public const string Folder = "files/trial";

    /// <summary>In <see cref="Folder"/>: the app they were sent to and what each file was.</summary>
    public const string SentFile = Folder + "/sent.txt";

    /// <summary>The id of the app a game is tried with.</summary>
    public static string ApplicationId(GameProject project) => AndroidExport.ApplicationId(project) + ".trial";

    internal IReadOnlyList<string> HostProperties() => [$"-p:BrlsTrialRuntime={Runtime}"];

    /// <summary>One name for all an APK is made from beside the packages: while it is the same, so is the APK.</summary>
    internal static string Stamp(string engineRoot, IEnumerable<string> arguments, string bootstrapFile, string? iconFolder)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Add(string text) => hash.AppendData(Encoding.UTF8.GetBytes(text + "\n"));
        foreach (var argument in arguments)
        {
            Add(argument);
        }

        foreach (var folder in new[] { Path.GetDirectoryName(bootstrapFile)!, iconFolder }.Where(Directory.Exists))
        {
            foreach (var file in Directory.EnumerateFiles(folder!, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                Add(Path.GetFileName(file));
                hash.AppendData(File.ReadAllBytes(file));
            }
        }

        if (EngineLocation.InstalledVersion(engineRoot) is { } installed)
        {
            Add(installed.InformationalVersion);
        }
        else
        {
            // The engine's sources: whoever changes them wants the change on the phone.
            foreach (var file in Directory.EnumerateFiles(Path.Combine(engineRoot, "src", "Engine"), "*", SearchOption.AllDirectories)
                .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")).Order(StringComparer.Ordinal))
            {
                Add($"{file} {File.GetLastWriteTimeUtc(file).Ticks}");
            }
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }
}

/// <summary>From a project to the game that runs on a phone.</summary>
/// <param name="adb">The phones.</param>
/// <param name="build">Builds the game for a phone (<see cref="Building"/>); tests give one that is ready.</param>
public sealed class AndroidTrialRun(AndroidDebugBridge adb, GameProject project, Func<AndroidTrial, CancellationToken, Task<BuildResult>> build)
{
    public string ApplicationId { get; } = AndroidTrial.ApplicationId(project);

    /// <summary>Where the app and the packages for a phone are made.</summary>
    public static string OutputDirectory(GameProject project) => (project ?? throw new ArgumentNullException(nameof(project))).ResolveProjectFile(Path.Combine("Builds", "phone"));

    /// <summary>The build a phone gets.</summary>
    public static Func<AndroidTrial, CancellationToken, Task<BuildResult>> Building(GameProject project, ILogger logger, Action<BuildStage>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        return (trial, stop) => new GameBuilder(logger).BuildAsync(project.ProjectFile, new BuildOptions
        {
            Profile = project.BuildProfiles.FirstOrDefault(AndroidExport.IsAndroid)?.Name,
            Configuration = "Release",
            Target = AndroidExport.Target,
            OutputDirectory = OutputDirectory(project),
            Quick = true,
            Trial = trial,
            Progress = progress,
        }, stop);
    }

    /// <summary>Builds the game, brings the phone up to it and starts it.</summary>
    /// <param name="remove">The user agreed to lose the app that is there, and its saves (<see cref="AndroidTrouble.OtherKey"/>).</param>
    /// <param name="progress">Told each step in a few words.</param>
    /// <returns>The build; when it succeeded the game runs, and <c>Since</c> is the phone's clock at its start.</returns>
    /// <exception cref="AndroidDeviceException">The phone did not take it.</exception>
    public async Task<(BuildResult Build, string Since)> RunAsync(AndroidDevice device, bool remove, Action<string> progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(progress);
        progress("Building the game");
        var result = await build(new AndroidTrial(device.Runtime!), cancellationToken).ConfigureAwait(false);
        if (!result.Succeeded || result.Executable is not { } apk)
        {
            return (result, "");
        }

        var output = Path.GetDirectoryName(apk)!;
        var stamp = (await File.ReadAllTextAsync(Path.Combine(output, AndroidTrial.StampFile), cancellationToken).ConfigureAwait(false)).Trim();
        if (remove)
        {
            await adb.RemoveAsync(device, ApplicationId, cancellationToken).ConfigureAwait(false);
        }

        var there = Read(await adb.ReadAsync(device, ApplicationId, AndroidTrial.SentFile, cancellationToken).ConfigureAwait(false));
        if (there.GetValueOrDefault(AndroidTrial.StampFile) != stamp)
        {
            progress($"Installing the app ({GamePackager.FormatSize(new FileInfo(apk).Length)}). The phone may ask you");
            await adb.InstallAsync(device, apk, ApplicationId, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await adb.StopAsync(device, ApplicationId, cancellationToken).ConfigureAwait(false); // it reads the files that change now
        }

        await SendAsync(device, output, stamp, there, progress, cancellationToken).ConfigureAwait(false);
        progress("Starting");
        return (result, await adb.StartAsync(device, ApplicationId, cancellationToken).ConfigureAwait(false));
    }

    private async Task SendAsync(AndroidDevice device, string output, string stamp, Dictionary<string, string> there, Action<string> progress, CancellationToken cancellationToken)
    {
        var data = GamePackage.FindDataDirectory(output) ?? throw new AndroidDeviceException(AndroidTrouble.Other, $"The build left no packages in {output}.");
        var folder = Path.GetFileName(data);
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(data))
        {
            await using var stream = File.OpenRead(file);
            files[$"{folder}/{Path.GetFileName(file)}"] = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        }

        var changed = files.Where(f => there.GetValueOrDefault(f.Key) != f.Value).Select(f => f.Key).ToList();
        var gone = there.Keys.Where(k => k != AndroidTrial.StampFile && !files.ContainsKey(k)).ToList();
        if (changed.Count == 0 && gone.Count == 0 && there.GetValueOrDefault(AndroidTrial.StampFile) == stamp)
        {
            return;
        }

        // Without the list everything is sent again: what a pulled cable leaves half done counts as not there.
        await adb.DeleteAsync(device, ApplicationId, [AndroidTrial.SentFile, .. gone.Select(g => $"{AndroidTrial.Folder}/{g}")], cancellationToken).ConfigureAwait(false);
        var bytes = changed.Sum(c => new FileInfo(Path.Combine(output, c)).Length);
        progress($"Sending {GamePackager.FormatSize(bytes)}");
        foreach (var file in changed)
        {
            await adb.WriteAsync(device, ApplicationId, Path.Combine(output, file), $"{AndroidTrial.Folder}/{file}", cancellationToken).ConfigureAwait(false);
        }

        var list = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(list, string.Concat(files.Append(new(AndroidTrial.StampFile, stamp)).Select(f => $"{f.Value} {f.Key}\n")), cancellationToken).ConfigureAwait(false);
            await adb.WriteAsync(device, ApplicationId, list, AndroidTrial.SentFile, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(list);
        }
    }

    private static Dictionary<string, string> Read(string? sent) =>
        (sent ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split(' ', 2)).Where(p => p.Length == 2).DistinctBy(p => p[1]).ToDictionary(p => p[1], p => p[0], StringComparer.Ordinal);
}
