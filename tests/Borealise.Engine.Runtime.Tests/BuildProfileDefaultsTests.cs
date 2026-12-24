// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-24.

namespace Borealise.Engine.Runtime.Tests;

public sealed class BuildProfileDefaultsTests
{
    [Theory]
    [InlineData(true, "linux-x64", "windows", "win-x64")]
    [InlineData(false, "win-x64", "linux", "linux-x64")]
    public void AProjectWithoutProfiles_BuildsForTheSystemItIsMadeOn(bool linux, string own, string other, string otherTarget)
    {
        var profiles = BuildProfile.DefaultsOn(linux);
        Assert.Equal([("debug", "Debug", own), ("release", "Release", own), (other, "Release", otherTarget)], profiles.Select(p => (p.Name, p.Configuration, p.Target)));
        Assert.Equal(BuildProfile.DefaultsOn(OperatingSystem.IsLinux()).Select(p => p.Target), new GameProject().EffectiveBuildProfiles.Select(p => p.Target));
    }
}
