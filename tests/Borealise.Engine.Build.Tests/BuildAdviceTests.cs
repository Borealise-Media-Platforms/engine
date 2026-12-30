// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

using System.Text.RegularExpressions;
using Borealise.Engine.Runtime;
using Xunit;

namespace Borealise.Engine.Build.Tests;

public sealed partial class BuildAdviceTests
{
    [Fact]
    public void ACode_IsEitherAnErrorOrAWarning()
    {
        var found = Directory.EnumerateFiles(Path.Combine(EngineLocation.FindRoot(), "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f) is ".cs" or ".csproj" or ".targets" && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => Code().Matches(File.ReadAllText(f)).Select(m => (Code: m.Groups["code"].Value, Kind: m.Groups["kind"].Value)))
            .Distinct().ToList();
        Assert.True(found.Count > 50);
        Assert.Equal(["BRLB139", "BRLB514"], found.GroupBy(f => f.Code).Where(g => g.Count() > 1).Select(g => g.Key).Order(StringComparer.Ordinal)); // one thing, worse for Google Play and in a release
    }

    [Fact]
    public void AnError_SaysWhatToDo()
    {
        Assert.Contains("Close the game", BuildDiagnostic.Error("BRLB409", "Could not replace the previous build").ToString(), StringComparison.Ordinal);
        Assert.Contains("disk is full", BuildDiagnostic.Error("BRLB403", "x.cs: No space left on device").Fix, StringComparison.Ordinal);
        Assert.Null(BuildDiagnostic.Error("BRLB999", "Something else").Fix);
    }

    [Fact]
    public void AFailedPublish_BeginsWithItsFirstError()
    {
        var failed = BuildDiagnostics.OfPublish(new DotnetResult(1, "Restoring...\nwarning NU1: hm\n/a/Game.cs(3,4): error CS0103: no such name\nmore\n", TimeSpan.Zero));
        Assert.StartsWith("/a/Game.cs(3,4): error CS0103", failed.Message, StringComparison.Ordinal);
        Assert.Contains("Restoring...", failed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AQuickBuild_HasItsOwnFolder_AndLeavesTheProfileAlone()
    {
        var profile = new BuildProfile { Name = "release", OutputDirectory = "Out" };
        var project = new GameProject { BuildProfiles = [profile] };
        var quick = GameBuilder.ResolveProfile(project, new BuildOptions { Quick = true }, [])!;
        Assert.False(quick.ReadyToRun);
        Assert.Equal(Path.Combine("Builds", "quick"), quick.OutputDirectory);
        Assert.True(profile.ReadyToRun);
        Assert.Equal("Out", GameBuilder.ResolveProfile(project, new BuildOptions(), [])!.OutputDirectory);
    }

    [GeneratedRegex("""(?<kind>BuildDiagnostic\.(Error|Warning)\(|Code=)"(?<code>BRLB[0-9]{3})""")]
    private static partial Regex Code();
}
