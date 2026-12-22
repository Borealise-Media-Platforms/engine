// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

namespace Borealise.Engine.Build;

/// <summary>
/// The game's own Android key, from the build's environment. Without it an APK keeps the SDK's debug signature.
/// Android updates an app only from the same key, so a game already out with another one names it too
/// (<paramref name="OldKeystore"/>) with the lineage in which that key hands over to the new one
/// (<c>apksigner rotate</c>): both sign, and players update without installing again.
/// </summary>
/// <param name="Keystore">A keystore holding one key (<c>BRLS_ANDROID_KEYSTORE</c>); its password is <see cref="PasswordVariable"/>.</param>
/// <param name="OldKeystore">The keystore of the key players' installs have (<c>BRLS_ANDROID_OLD_KEYSTORE</c>), or null; its password is <see cref="OldPasswordVariable"/>, or the SDK's debug one.</param>
/// <param name="Lineage">The lineage file (<c>BRLS_ANDROID_LINEAGE</c>), or null.</param>
public sealed record AndroidSigning(string Keystore, string? OldKeystore = null, string? Lineage = null)
{
    public const string PasswordVariable = "BRLS_ANDROID_KEYSTORE_PASSWORD";
    public const string OldPasswordVariable = "BRLS_ANDROID_OLD_KEYSTORE_PASSWORD";

    /// <summary>What the environment asks for; null when it names no key. An unusable setting is an error (BRLB131): a release must not go out with the wrong signature.</summary>
    public static AndroidSigning? FromEnvironment(Func<string, string?> read, List<BuildDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(diagnostics);
        if (read("BRLS_ANDROID_KEYSTORE") is not { Length: > 0 } keystore)
        {
            return null;
        }

        var (old, lineage) = (read("BRLS_ANDROID_OLD_KEYSTORE"), read("BRLS_ANDROID_LINEAGE"));
        (old, lineage) = (old is { Length: > 0 } ? old : null, lineage is { Length: > 0 } ? lineage : null);
        foreach (var file in new[] { keystore, old, lineage }.OfType<string>().Where(f => !File.Exists(f)))
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB131", $"The Android signing file does not exist: {file}"));
        }

        if (read(PasswordVariable) is not { Length: > 0 })
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB131", $"BRLS_ANDROID_KEYSTORE is set without {PasswordVariable}."));
        }

        if (old is null != lineage is null)
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB131", "BRLS_ANDROID_OLD_KEYSTORE and BRLS_ANDROID_LINEAGE go together: the old key and the file in which it hands over to the new one."));
        }

        return new AndroidSigning(keystore, old, lineage);
    }

    /// <summary>apksigner's arguments. Passwords stay in the environment, off the command line.</summary>
    /// <param name="oldPasswordSet">Whether <see cref="OldPasswordVariable"/> is set; the SDK's debug keystore has a well-known one.</param>
    public IReadOnlyList<string> Arguments(string apk, string signed, bool oldPasswordSet)
    {
        List<string> arguments = ["sign"];
        if (OldKeystore is not null && Lineage is not null)
        {
            arguments.AddRange(["--lineage", Lineage, "--ks", OldKeystore, "--ks-pass", oldPasswordSet ? "env:" + OldPasswordVariable : "pass:android", "--next-signer"]);
        }

        arguments.AddRange(["--ks", Keystore, "--ks-pass", "env:" + PasswordVariable, "--out", signed, apk]);
        return arguments;
    }

    /// <summary>Signs <paramref name="apk"/> again, into <paramref name="signed"/>, and checks the result.</summary>
    public async Task<IReadOnlyList<BuildDiagnostic>> SignAsync(string apk, string signed, CancellationToken cancellationToken)
    {
        if (FindApkSigner() is not { } jar)
        {
            return [BuildDiagnostic.Error("BRLB132", "apksigner was not found: install the Android SDK's build-tools and set ANDROID_HOME.")];
        }

        var java = Environment.GetEnvironmentVariable("JAVA_HOME") is { Length: > 0 } home ? Path.Combine(home, "bin", "java") : "java";
        var oldPasswordSet = Environment.GetEnvironmentVariable(OldPasswordVariable) is { Length: > 0 };
        foreach (var step in new[] { Arguments(apk, signed, oldPasswordSet), ["verify", signed] })
        {
            var result = await DotnetCli.RunProcessAsync(java, ["-jar", jar, .. step], Path.GetDirectoryName(signed)!, TimeSpan.FromMinutes(5), cancellationToken).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                return [BuildDiagnostic.Error("BRLB132", $"apksigner {step[0]} failed: {result.StartError ?? result.Output.Trim()}")];
            }
        }

        return [];
    }

    private static string? FindApkSigner()
    {
        var sdk = Environment.GetEnvironmentVariable("ANDROID_HOME") is { Length: > 0 } home
            ? home
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk");
        var tools = Path.Combine(sdk, "build-tools");
        return !Directory.Exists(tools) ? null : Directory.EnumerateDirectories(tools)
            .OrderByDescending(d => Version.TryParse(Path.GetFileName(d).Split('-')[0], out var version) ? version : new Version())
            .Select(d => Path.Combine(d, "lib", "apksigner.jar")).FirstOrDefault(File.Exists);
    }
}
