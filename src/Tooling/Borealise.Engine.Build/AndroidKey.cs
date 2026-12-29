// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Security.Cryptography;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build;

/// <summary>
/// The key a game's APKs are signed with on this computer: a keystore and its password in a folder of the user's, outside the project, so that
/// neither gets into version control. Android takes an update only from the same key: whoever loses the folder has lost the game's updates.
/// Builds use it by themselves; a key in the build's environment (<see cref="AndroidSigning.FromEnvironment"/>) goes first.
/// </summary>
/// <param name="Folder">Holds <see cref="KeystoreFile"/> and <see cref="PasswordFile"/>. Copied to another computer it works there too.</param>
public sealed record AndroidKey(string Folder)
{
    public const string KeystoreFile = "game.keystore";
    public const string PasswordFile = "password.txt";

    public string Keystore => Path.Combine(Folder, KeystoreFile);

    public string Password => Path.Combine(Folder, PasswordFile);

    /// <summary>The highest version number built with this key, so that a lower one is noticed (<see cref="AndroidExport.CheckVersion"/>).</summary>
    public int? LastVersion
    {
        get => File.Exists(VersionFile) && int.TryParse(File.ReadAllText(VersionFile), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var code) ? code : null;
    }

    private string VersionFile => Path.Combine(Folder, "last-version.txt");

    /// <summary>A build with this key came out. Without the key nothing is kept: it was a test.</summary>
    public void Built(int versionCode)
    {
        if (Exists && versionCode > (LastVersion ?? 0))
        {
            File.WriteAllText(VersionFile, versionCode.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    public bool Exists => File.Exists(Keystore) && File.Exists(Password);

    /// <summary>The place of an app's key on this computer, whether it has one or not.</summary>
    /// <param name="applicationId">See <see cref="AndroidExport.ApplicationId"/>.</param>
    public static AndroidKey For(string applicationId)
    {
        ArgumentException.ThrowIfNullOrEmpty(applicationId);
        return new AndroidKey(Path.Combine(SigningKeys.DevelopmentKeyDirectory, "AndroidKeys", applicationId));
    }

    /// <summary>Makes the key, good for 50 years, with a password nobody has to think of. Null when done, else what went wrong.</summary>
    /// <exception cref="IOException">There is a key already, or the folder cannot be written.</exception>
    public async Task<string?> CreateAsync(string gameName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(gameName);
        if (File.Exists(Keystore) || File.Exists(Password))
        {
            throw new IOException($"There is a key in {Folder} already.");
        }

        if (!AndroidTools.HasJdk(AndroidTools.Jdk))
        {
            return "Making a key needs a Java Development Kit. Publish for Android once: it gets the tools.";
        }

        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(Folder);
        }
        else
        {
            Directory.CreateDirectory(Folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        await File.WriteAllTextAsync(Password, RandomNumberGenerator.GetHexString(32), cancellationToken).ConfigureAwait(false);
        var made = await DotnetCli.RunProcessAsync(AndroidTools.Java("keytool"),
            ["-genkeypair", "-keystore", Keystore, "-storetype", "PKCS12", "-storepass:file", Password, "-alias", "game", "-keyalg", "RSA", "-keysize", "4096", "-validity", "18250",
             "-dname", $"CN={GamePackage.ExecutableNameFor(gameName)}"], Folder, TimeSpan.FromMinutes(2), cancellationToken).ConfigureAwait(false);
        if (made.Succeeded && File.Exists(Keystore))
        {
            return null;
        }

        File.Delete(Password);
        return $"keytool failed: {made.StartError ?? made.Output.Trim()}";
    }
}
