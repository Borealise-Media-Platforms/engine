// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.IO.Packages;
using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build;

/// <summary>
/// Android builds (target <see cref="Target"/>): Borealise.Engine.GameHost.Android, an APK for arm64 phones and x86_64
/// emulators with the game's signed packages in its assets and the game's C# loaded from them, as on the desktop. The
/// build needs the .NET <c>android</c> workload, the Android SDK and a JDK (see docs/build-system/android-export.md).
/// </summary>
public static class AndroidExport
{
    public const string Target = GameTargets.Android;

    /// <summary>Modules an Android build cannot have: native code that has no Android build.</summary>
    private static readonly Dictionary<string, string> UnsupportedModules = new(StringComparer.Ordinal)
    {
        ["browser"] = "the embedded browser (CEF) is Windows only",
        ["browser.audio"] = "the embedded browser (CEF) is Windows only",
        ["browser.2d"] = "the embedded browser (CEF) is Windows only",
        ["browser.3d"] = "the embedded browser (CEF) is Windows only",
        ["devtools"] = "the debug UI (ImGui) is native code without an Android build",
    };

    public static bool IsAndroid(BuildProfile profile) => (profile ?? throw new ArgumentNullException(nameof(profile))).Target == Target;

    /// <summary>The APK in the output folder.</summary>
    public static string ApkFile(string executableName) => executableName + ".apk";

    /// <summary>The app bundle beside it, for Google Play (<see cref="AndroidSettings.GooglePlay"/>).</summary>
    public static string BundleFile(string executableName) => executableName + ".aab";

    /// <summary>The app's id: the project's, or one of the executable's name, as the host project makes it.</summary>
    public static string ApplicationId(GameProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var name = project.BuildProfiles.FirstOrDefault(IsAndroid)?.ExecutableName ?? GamePackage.ExecutableNameFor(project.Name);
        return project.Android.ApplicationId ?? "com.brlsengine." + name.ToLowerInvariant();
    }

    /// <summary>BRLB128 (a module without an Android build), BRLB129 (ahead-of-time scripts).</summary>
    public static IEnumerable<BuildDiagnostic> Check(BuildProfile profile, ModuleResolution resolution)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(resolution);
        foreach (var module in resolution.Modules.Where(m => UnsupportedModules.ContainsKey(m.Id)))
        {
            yield return BuildDiagnostic.Error("BRLB128", $"Module '{module.Id}' is not available in Android builds: {UnsupportedModules[module.Id]}. Turn it off in the project's modules, or build for win-x64.");
        }

        if (profile.ScriptingBackend == "aot")
        {
            yield return BuildDiagnostic.Error("BRLB129", "Android builds run the game's C# on the .NET runtime of the app; use the jit scripting backend.");
        }
    }

    /// <summary>
    /// Publishes the Android host with the game's data folder (<paramref name="dataDirectory"/>) in its assets and
    /// copies the signed APK to <paramref name="packageDirectory"/>. It is signed with the game's key when the environment
    /// names one (<see cref="AndroidSigning"/>), otherwise with the SDK's debug key.
    /// </summary>
    /// <param name="orientation">How the phone is held.</param>
    /// <param name="applicationId">The app's id; null makes one of the executable's name.</param>
    /// <param name="key">The game's key on this computer; the environment's goes first.</param>
    /// <param name="bundle">Also makes the app bundle for Google Play.</param>
    /// <param name="permissions">What the game's code needs to ask the player for.</param>
    /// <param name="trial">An app to try the game with on one phone, without the packages.</param>
    /// <param name="keyPrint">Names the packages' key, which <paramref name="packageKey"/> hides differently in every build.</param>
    /// <param name="previous">The folder of the last trial: its APK is used again when it would come out the same.</param>
    /// <param name="icon">The resource folder of <see cref="AndroidIcon"/>; null keeps Android's default icon.</param>
    public static async Task<IReadOnlyList<BuildDiagnostic>> PublishApkAsync(string engineRoot, BuildProfile profile, string executableName, string title, string? packageKey,
        PackageVerificationKey verificationKey, string workDirectory, string dataDirectory, string packageDirectory, string bootstrap, PipelineVersion? version, CancellationToken cancellationToken, CrashReporting.SentryTarget? sentry = null, Version? gameVersion = null, string? icon = null, AndroidOrientation orientation = AndroidOrientation.Landscape, string? applicationId = null, AndroidPermissions permissions = default, AndroidKey? key = null, bool bundle = false,
        AndroidTrial? trial = null, string? keyPrint = null, string? previous = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(verificationKey);
        var hostProject = EngineLocation.AndroidHostProject(engineRoot);
        if (!File.Exists(hostProject))
        {
            return [BuildDiagnostic.Error("BRLB401", $"Android host project not found : {hostProject}")];
        }

        if (await AndroidTools.MissingAsync(engineRoot, cancellationToken).ConfigureAwait(false) is { Count: > 0 } missing)
        {
            return [BuildDiagnostic.Error("BRLB418", $"Android builds need {string.Join(" and ", missing)}. Get them with: brls tools android ({AndroidTools.Size})")];
        }

        List<BuildDiagnostic> signingProblems = [];
        var signing = trial is not null ? null : AndroidSigning.FromEnvironment(Environment.GetEnvironmentVariable, signingProblems) ?? (key is null ? null : AndroidSigning.FromComputer(key));
        if (signingProblems.HasErrors())
        {
            return signingProblems; // before the minutes of building
        }

        (applicationId, title) = trial is null ? (applicationId, title) : ((applicationId ?? "com.brlsengine." + executableName.ToLowerInvariant()) + ".trial", title + " (trial)");
        List<string> made = // what the APK depends on beside the packages, the build's number and the hidden key
        [
            $"-p:BrlsTarget={Target}", // flows to referenced libraries (no Windows or Linux native libraries in the APK)
            $"-p:BrlsGameName={executableName}",
            $"-p:BrlsGameTitle={Escaped(title)}",
            $"-p:BrlsVerificationKey={Convert.ToHexString(Convert.FromBase64String(verificationKey.ToBase64()))}",
            $"-p:BrlsBootstrap={bootstrap}",
            $"-p:ApplicationVersion={(trial is null ? VersionCode(gameVersion) : 1)}",
            $"-p:ApplicationDisplayVersion={(gameVersion is null ? "1.0" : gameVersion.ToString(3))}",
            $"-p:BrlsOrientation={orientation}",
            .. permissions.HostProperties(),
            .. trial?.HostProperties() ?? [],
        ];
        if (applicationId is not null)
        {
            made.Add($"-p:BrlsApplicationId={applicationId}");
        }

        if (icon is not null)
        {
            made.Add($"-p:BrlsIconResources={icon}");
        }

        var target = Path.Combine(packageDirectory, ApkFile(executableName));
        var stamp = trial is null ? null : AndroidTrial.Stamp(engineRoot, [.. made, profile.Configuration, keyPrint ?? ""], bootstrap, icon);
        if (stamp is not null)
        {
            var (oldApk, oldStamp) = (Path.Combine(previous ?? "", ApkFile(executableName)), Path.Combine(previous ?? "", AndroidTrial.StampFile));
            await File.WriteAllTextAsync(Path.Combine(packageDirectory, AndroidTrial.StampFile), stamp, cancellationToken).ConfigureAwait(false);
            if (previous is not null && File.Exists(oldApk) && File.Exists(oldStamp) && await File.ReadAllTextAsync(oldStamp, cancellationToken).ConfigureAwait(false) == stamp)
            {
                File.Copy(oldApk, target, overwrite: true);
                return [];
            }
        }

        // A kept artifacts folder let the SDK's Java-callable-wrapper pass go stale: after an engine change the APK
        // came out without its JNI marshal methods, so the game died at onCreate (UnsatisfiedLinkError). Start clean.
        var publish = Path.Combine(workDirectory, "AndroidHost");
        var artifacts = Path.Combine(workDirectory, "artifacts-android");
        foreach (var folder in new[] { publish, artifacts })
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        List<string> arguments =
        [
            "publish", hostProject, "-c", profile.Configuration, "-o", publish,
            "--artifacts-path", artifacts,
            "-nologo", "-v:q", "-clp:NoSummary;ForceNoAlign", "-p:GenerateFullPaths=true",
            .. made,
            $"-p:BrlsPackageKey={packageKey}",
            "-p:Deterministic=true", "-p:ContinuousIntegrationBuild=true",
        ];
        if (trial is null)
        {
            arguments.Add($"-p:BrlsGameData={dataDirectory}");
        }

        if (bundle)
        {
            arguments.Add("-p:BrlsBundle=true");
        }

        arguments.AddRange(ToolchainProperties());
        if (sentry is not null)
        {
            arguments.AddRange(SentrySymbols.HostProperties(sentry));
        }

        if (version is not null)
        {
            arguments.Add(version.MsBuildProperty);
        }

        var result = await DotnetCli.RunAsync(arguments, engineRoot, TimeSpan.FromMinutes(30), cancellationToken).ConfigureAwait(false);
        if (result.StartError is { } error)
        {
            return [BuildDiagnostic.Error("BRLB402", error)];
        }

        List<BuildDiagnostic> diagnostics = [.. ScriptCompiler.ParseDiagnostics(result.Output).Select(BuildDiagnostic.FromScript)];
        if (result.ExitCode != 0 && !diagnostics.HasErrors())
        {
            diagnostics.Add(BuildDiagnostics.OfPublish(result));
        }

        if (diagnostics.HasErrors())
        {
            return diagnostics;
        }

        if (Directory.EnumerateFiles(publish, "*-Signed.apk").FirstOrDefault() is not { } apk)
        {
            return [BuildDiagnostic.Error("BRLB403", $"dotnet publish made no signed APK in {publish}.")];
        }

        if (signing is null)
        {
            File.Copy(apk, target, overwrite: true);
            if (trial is null)
            {
                diagnostics.Add(BuildDiagnostic.Warning("BRLB133", $"The app is signed with this computer's test key. {(bundle ? "Google Play refuses that, and p" : "P")}hones take updates only from the same key: before you give the game away, make its own in Build Settings, Android, Create Key."));
            }
        }
        else
        {
            diagnostics.AddRange(await signing.SignAsync(apk, target, cancellationToken).ConfigureAwait(false));
            File.Delete(target + ".idsig"); // apksigner's file for adb's incremental installs
        }

        if (bundle && !diagnostics.HasErrors())
        {
            diagnostics.AddRange(await FinishBundleAsync(publish, Path.Combine(packageDirectory, BundleFile(executableName)), signing, cancellationToken).ConfigureAwait(false));
        }

        if (!diagnostics.HasErrors())
        {
            diagnostics.AddRange(SmallPages(target, bundle));
        }

        return diagnostics;
    }

    /// <summary>
    /// BRLB139: 64-bit libraries that newer phones, with memory pages of 16 KB, cannot load. Google Play refuses an app with one, so with a
    /// bundle it is an error.
    /// </summary>
    public static IReadOnlyList<BuildDiagnostic> SmallPages(string apk, bool bundle)
    {
        using var zip = System.IO.Compression.ZipFile.OpenRead(apk);
        var small = zip.Entries.Where(e => e.FullName.EndsWith(".so", StringComparison.Ordinal) && (e.FullName.StartsWith("lib/arm64-v8a/", StringComparison.Ordinal) || e.FullName.StartsWith("lib/x86_64/", StringComparison.Ordinal)))
            .Where(e =>
            {
                using var stream = e.Open();
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                return !HasLargePages(memory.ToArray());
            }).Select(e => e.FullName).ToList();
        var text = $"Phones with memory pages of 16 KB cannot load {string.Join(", ", small)}. Get a version of it built for them (NDK 28, or the linker's -z max-page-size=16384).";
        return small.Count == 0 ? [] : [bundle ? BuildDiagnostic.Error("BRLB139", text) : BuildDiagnostic.Warning("BRLB139", text)];
    }

    /// <summary>Whether every part of a 64-bit ELF library that is loaded starts at a multiple of 16 KB. What is no such library passes.</summary>
    public static bool HasLargePages(ReadOnlySpan<byte> library)
    {
        if (library.Length < 64 || !library[..4].SequenceEqual("\u007fELF"u8) || library[4] != 2 || library[5] != 1)
        {
            return true;
        }

        var at = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(library[32..]);
        var size = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(library[54..]);
        var count = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(library[56..]);
        for (var i = 0; i < count; i++)
        {
            var from = at + ((ulong)i * size);
            if (size < 56 || from + 56 > (ulong)library.Length)
            {
                return true;
            }

            var part = library[(int)from..];
            if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(part) == 1 && System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(part[48..]) < 16384)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// BRLB137 (a bundle for Google Play of a game without a version) and BRLB138 (a version that is not above the one given away last): neither
    /// store nor phone takes an update with a lower number.
    /// </summary>
    /// <param name="last">The highest number built with the game's key on this computer; null for none.</param>
    public static IEnumerable<BuildDiagnostic> CheckVersion(Version? version, bool bundle, int? last)
    {
        if (bundle && version is null)
        {
            yield return BuildDiagnostic.Error("BRLB137", "Google Play needs a version that grows with every update. Give the game one in Project Settings, such as 0.1.0.");
        }
        else if (last is { } before && VersionCode(version) is var code && (code < before || (bundle && code == before)))
        {
            yield return BuildDiagnostic.Warning("BRLB138", $"The last build of this game had the version {VersionOf(before)}, and this one is {(code == before ? "the same" : $"{VersionOf(code)}, which is lower")}: {(bundle ? "Google Play and phones refuse" : "phones refuse")} it as an update. Use {VersionOf(before + 1)} or higher in Project Settings.");
        }
    }

    private static string VersionOf(int code) => $"{code / 10_000_000}.{code / 100_000 % 100}.{code % 100_000}";

    private static async Task<IReadOnlyList<BuildDiagnostic>> FinishBundleAsync(string publish, string target, AndroidSigning? signing, CancellationToken cancellationToken)
    {
        var made = Directory.EnumerateFiles(publish, "*.aab").ToLookup(f => f.EndsWith("-Signed.aab", StringComparison.Ordinal));
        if ((signing is null ? made[true] : made[false]).FirstOrDefault() is not { } bundle)
        {
            return [BuildDiagnostic.Error("BRLB403", $"dotnet publish made no app bundle in {publish}.")];
        }

        if (signing is not null)
        {
            return await signing.SignBundleAsync(bundle, target, cancellationToken).ConfigureAwait(false);
        }

        File.Copy(bundle, target, overwrite: true);
        return [];
    }

    /// <summary>For a value of an MSBuild property on the command line: "Run; Hide, 100%" would end at the semicolon.</summary>
    private static string Escaped(string value) => value.Replace("%", "%25", StringComparison.Ordinal).Replace(";", "%3B", StringComparison.Ordinal).Replace(",", "%2C", StringComparison.Ordinal);

    /// <summary>
    /// Android's own version number, which must grow for an update to install over the last one: 0.1.886 is 100886.
    /// 1 for a game without a version.
    /// </summary>
    public static int VersionCode(Version? version) =>
        version is null ? 1 : Math.Max(1, (Math.Clamp(version.Major, 0, 200) * 10_000_000) + (Math.Clamp(version.Minor, 0, 99) * 100_000) + Math.Clamp(version.Build, 0, 99_999));

    private static IEnumerable<string> ToolchainProperties() => [$"-p:AndroidSdkDirectory={AndroidTools.Sdk}", $"-p:JavaSdkDirectory={AndroidTools.Jdk}"];
}
