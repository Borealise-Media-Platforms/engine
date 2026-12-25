// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine.Build.Tests;

public sealed class AndroidToolsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("brls-android-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("==workloadListJsonOutputStart==\n{\"installed\":[\"android\",\"wasm-tools\"],\"updateAvailable\":[]}\n==workloadListJsonOutputEnd==", true)]
    [InlineData("{\"installed\":[\"wasm-tools\"]}", false)]
    [InlineData("The command could not be loaded", null)]
    [InlineData("{ broken", null)]
    public void TheWorkload_IsReadFromWhatDotnetSays(string output, bool? there) => Assert.Equal(there, AndroidTools.HasWorkload(output));

    [Fact]
    public void WhatIsMissing_IsNamed()
    {
        Assert.Empty(AndroidTools.Missing(true, true, true));
        Assert.Equal(2, AndroidTools.Missing(true, false, false).Count);
        Assert.False(AndroidTools.HasSdk(_folder));
        Directory.CreateDirectory(Path.Combine(_folder, "platforms", "android-36"));
        Assert.False(AndroidTools.HasSdk(_folder)); // half an install is none
        Directory.CreateDirectory(Path.Combine(_folder, "build-tools", "36.0.0"));
        Assert.True(AndroidTools.HasSdk(_folder));
        Assert.False(AndroidTools.HasJdk(_folder));
    }

    [Theory]
    [InlineData("JAVA_VERSION=\"21.0.5\"", true)]
    [InlineData("IMPLEMENTOR=\"x\"\nJAVA_VERSION=\"17\"", true)]
    [InlineData("JAVA_VERSION=\"25.0.1\"", false)] // the build would stop at XA0030
    [InlineData("JAVA_VERSION=\"1.8.0_402\"", false)]
    [InlineData("", false)]
    public void OnlyAJdkThatAndroidBuildsTake_Counts(string release, bool good)
    {
        Directory.CreateDirectory(Path.Combine(_folder, "bin"));
        File.WriteAllText(Path.Combine(_folder, "bin", OperatingSystem.IsWindows() ? "javac.exe" : "javac"), "");
        Assert.False(AndroidTools.HasJdk(_folder));
        File.WriteAllText(Path.Combine(_folder, "release"), release);
        Assert.Equal(good, AndroidTools.HasJdk(_folder));
    }
}
