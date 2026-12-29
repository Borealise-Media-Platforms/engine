// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;
using Borealise.Engine.Versioning;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Build;

/// <summary>
/// What Android builds need beside the .NET SDK: its <c>android</c> workload, Google's Android SDK and a JDK. Whether they are
/// there, and getting them (<c>brls tools android</c>) for somebody who has never installed any of it.
/// </summary>
public static class AndroidTools
{
    /// <summary>What they take on the disk together.</summary>
    public const string Size = "about 4 GB";

    /// <summary>What Google wants agreed to before its SDK is downloaded.</summary>
    public const string Licenses = "https://developer.android.com/studio/terms";

    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "Android");

    /// <summary>The Android SDK builds use: ANDROID_HOME, else a folder of this user's.</summary>
    public static string Sdk => Environment.GetEnvironmentVariable("ANDROID_HOME") is { Length: > 0 } home ? home : Path.Combine(Folder, "Sdk");

    /// <summary>The JDK builds use: JAVA_HOME when Android's tools take its version, else a folder of this user's.</summary>
    public static string Jdk => Environment.GetEnvironmentVariable("JAVA_HOME") is { Length: > 0 } home && HasJdk(home) ? home : Path.Combine(Folder, "jdk");

    /// <summary>The program that talks to phones; the installer gets it with the SDK.</summary>
    public static string Adb => Path.Combine(Sdk, "platform-tools", OperatingSystem.IsWindows() ? "adb.exe" : "adb");

    /// <summary>A program of that JDK: "java", "keytool", "jarsigner".</summary>
    internal static string Java(string program) => Path.Combine(Jdk, "bin", OperatingSystem.IsWindows() ? program + ".exe" : program);

    /// <summary>What is missing, in words; empty when a build can start. .NET not answering counts as nothing missing: the build then says what is wrong.</summary>
    public static async Task<IReadOnlyList<string>> MissingAsync(string directory, CancellationToken cancellationToken)
    {
        var result = await DotnetCli.RunAsync(["workload", "list", "--machine-readable"], directory, TimeSpan.FromMinutes(2), cancellationToken).ConfigureAwait(false);
        return Missing(!result.Succeeded || HasWorkload(result.Output) != false, HasSdk(Sdk), HasJdk(Jdk));
    }

    public static IReadOnlyList<string> Missing(bool workload, bool sdk, bool jdk) =>
        [.. new[] { (workload, ".NET's android workload"), (sdk, "Google's Android SDK"), (jdk, "a Java Development Kit") }.Where(t => !t.Item1).Select(t => t.Item2)];

    /// <summary>Reads <c>dotnet workload list --machine-readable</c>: JSON between two marker lines. Null when it is none.</summary>
    public static bool? HasWorkload(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var (start, end) = (output.IndexOf('{', StringComparison.Ordinal), output.LastIndexOf('}'));
        if (start < 0 || end < start)
        {
            return null;
        }

        try
        {
            return JObject.Parse(output[start..(end + 1)])["installed"] is JArray installed ? installed.Any(w => (string?)w == "android") : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>An SDK with something to build against and the tools to pack with.</summary>
    public static bool HasSdk(string folder) => HasAny(Path.Combine(folder, "platforms")) && HasAny(Path.Combine(folder, "build-tools"));

    /// <summary>A JDK of a version .NET's Android tools build with: 17 to 21. They refuse a newer one.</summary>
    public static bool HasJdk(string folder) => File.Exists(Path.Combine(folder, "bin", OperatingSystem.IsWindows() ? "javac.exe" : "javac")) && JdkVersion(folder) is >= 17 and <= 21;

    /// <summary>The first number of JAVA_VERSION="21.0.5" in the JDK's own file; 0 when it does not say.</summary>
    private static int JdkVersion(string folder)
    {
        var file = Path.Combine(folder, "release");
        var line = File.Exists(file) ? File.ReadLines(file).FirstOrDefault(l => l.StartsWith("JAVA_VERSION=", StringComparison.Ordinal)) : null;
        return line is not null && int.TryParse(line["JAVA_VERSION=".Length..].Trim('"').Split('.')[0], out var version) ? version : 0;
    }

    /// <summary>
    /// Installs what is missing. The caller has the user's yes to Google's <see cref="Licenses"/>. Null when done, else what went wrong.
    /// </summary>
    /// <param name="progress">Told each line the installers say.</param>
    public static async Task<string?> InstallAsync(string engineRoot, Action<string> progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(progress);
        var list = await DotnetCli.RunAsync(["workload", "list", "--machine-readable"], engineRoot, TimeSpan.FromMinutes(2), cancellationToken).ConfigureAwait(false);
        if (list.StartError is { } none)
        {
            return none;
        }

        if (HasWorkload(list.Output) != true && await RunAsync(["workload", "install", "android"], engineRoot, progress, cancellationToken).ConfigureAwait(false) is { } workload)
        {
            return $".NET's android workload could not be installed:\n{workload}\nIf .NET belongs to the system, run this yourself: {(OperatingSystem.IsWindows() ? "" : "sudo ")}\"{DotnetProgram.Path}\" workload install android";
        }

        if (HasSdk(Sdk) && HasJdk(Jdk) && File.Exists(Adb))
        {
            return null;
        }

        // The workload knows which versions it wants; it takes them from Google and Microsoft into these folders.
        Directory.CreateDirectory(Sdk);
        Directory.CreateDirectory(Jdk);
        var work = Directory.CreateTempSubdirectory("brls-android-tools-").FullName;
        try
        {
            var project = Path.Combine(work, "Tools.csproj");
            await File.WriteAllTextAsync(project, """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net10.0-android</TargetFramework><SupportedOSPlatformVersion>26</SupportedOSPlatformVersion></PropertyGroup>
                </Project>
                """, cancellationToken).ConfigureAwait(false);
            if (await RunAsync(["build", project, "-t:InstallAndroidDependencies", $"-p:AndroidSdkDirectory={Sdk}", $"-p:JavaSdkDirectory={Jdk}", "-p:AcceptAndroidSDKLicenses=True", "-nologo", "-v:m"], work, progress, cancellationToken).ConfigureAwait(false) is { } failed)
            {
                return $"The Android SDK could not be installed:\n{failed}";
            }
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }

        return Missing(workload: true, HasSdk(Sdk), HasJdk(Jdk)) is { Count: > 0 } still ? $"Still missing after the install: {string.Join(", ", still)} ({Sdk}, {Jdk})." : null;
    }

    private static bool HasAny(string folder) => Directory.Exists(folder) && Directory.EnumerateDirectories(folder).Any();

    /// <summary>Runs dotnet and passes its lines on. Null when it succeeded, else the last of what it said.</summary>
    private static async Task<string?> RunAsync(IEnumerable<string> arguments, string directory, Action<string> progress, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(DotnetProgram.Path, arguments) { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var (name, value) in new[] { ("DOTNET_CLI_TELEMETRY_OPTOUT", "1"), ("DOTNET_NOLOGO", "1"), ("DOTNET_CLI_UI_LANGUAGE", "en"), ("MSBUILDDISABLENODEREUSE", "1") })
        {
            start.Environment[name] = value;
        }

        var last = new Queue<string>();
        void Heard(string? line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            lock (last)
            {
                last.Enqueue(line.Trim());
                if (last.Count > 8)
                {
                    last.Dequeue();
                }

                progress(line.Trim());
            }
        }

        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) => Heard(e.Data);
        process.ErrorDataReceived += (_, e) => Heard(e.Data);
        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            return $"Could not start '{start.FileName}': {ex.Message}";
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        lock (last)
        {
            return process.ExitCode == 0 ? null : string.Join('\n', last);
        }
    }
}
