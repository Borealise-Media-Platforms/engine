// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

namespace Borealise.Engine.Build.Tests;

public sealed class AndroidSigningTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-android-").FullName;
    private readonly Dictionary<string, string?> _environment = [];
    private readonly List<BuildDiagnostic> _diagnostics = [];

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void WithoutAKeyTheSdksSignatureStays()
    {
        Assert.Null(Read());
        Assert.Empty(_diagnostics);
    }

    [Fact]
    public void ANewKeySignsAloneAndItsPasswordStaysOffTheCommandLine()
    {
        _environment["BRLS_ANDROID_KEYSTORE"] = Touch("new.jks");
        _environment[AndroidSigning.PasswordVariable] = "secret";

        var arguments = Read()!.Arguments("in.apk", "out.apk", oldPasswordSet: false);

        Assert.Empty(_diagnostics);
        Assert.DoesNotContain("--lineage", arguments);
        Assert.DoesNotContain(arguments, a => a.Contains("secret", StringComparison.Ordinal));
        Assert.Equal(["--out", "out.apk", "in.apk"], arguments.TakeLast(3));
    }

    [Fact]
    public void TheOldKeySignsFirstWhenItHandsOver()
    {
        _environment["BRLS_ANDROID_KEYSTORE"] = Touch("new.jks");
        _environment[AndroidSigning.PasswordVariable] = "secret";
        _environment["BRLS_ANDROID_OLD_KEYSTORE"] = Touch("old.jks");
        _environment["BRLS_ANDROID_LINEAGE"] = Touch("lineage");

        var arguments = Read()!.Arguments("in.apk", "out.apk", oldPasswordSet: false).ToList();

        Assert.Empty(_diagnostics);
        Assert.True(arguments.FindIndex(a => a.EndsWith("old.jks", StringComparison.Ordinal)) < arguments.IndexOf("--next-signer"));
        Assert.True(arguments.FindIndex(a => a.EndsWith("new.jks", StringComparison.Ordinal)) > arguments.IndexOf("--next-signer"));
    }

    [Fact]
    public void AKeyOfThisComputer_GivesItsPasswordInAFile()
    {
        var key = new AndroidKey(_root);
        Assert.Null(AndroidSigning.FromComputer(key));
        Touch(AndroidKey.KeystoreFile);
        Assert.Null(AndroidSigning.FromComputer(key)); // half a key is none
        Touch(AndroidKey.PasswordFile);
        Assert.Contains("file:" + key.Password, AndroidSigning.FromComputer(key)!.Arguments("in.apk", "out.apk", oldPasswordSet: false));
        Assert.Equal("game", AndroidSigning.Alias("Keystore type: PKCS12\n\nYour keystore contains 1 entry\n\ngame, Dec 28, 2026, PrivateKeyEntry, \n"));
    }

    [Fact]
    public async Task AKeyOnceMade_IsNeverMadeOver()
    {
        var key = new AndroidKey(_root);
        Touch(AndroidKey.KeystoreFile);
        await Assert.ThrowsAsync<IOException>(() => key.CreateAsync("Game", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AHalfSetKeyStopsTheBuild()
    {
        _environment["BRLS_ANDROID_KEYSTORE"] = Path.Combine(_root, "missing.jks");
        _environment["BRLS_ANDROID_LINEAGE"] = Touch("lineage");
        Read();
        Assert.Equal(3, _diagnostics.Count(d => d.Code == "BRLB131")); // no file, no password, a lineage without its old key
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("0.1.886.0", 100_886)]
    [InlineData("0.2.900.0", 200_900)]
    [InlineData("1.0.1200.0", 10_001_200)]
    public void VersionCodesGrowWithTheVersion(string? version, int code) =>
        Assert.Equal(code, AndroidExport.VersionCode(version is null ? null : Version.Parse(version)));

    private AndroidSigning? Read() => AndroidSigning.FromEnvironment(_environment.GetValueOrDefault, _diagnostics);

    private string Touch(string name)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, "");
        return path;
    }
}
