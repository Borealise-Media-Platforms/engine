// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

namespace Borealise.Engine.Runtime.Tests;

public sealed class GameProjectModuleTargetsTests
{
    [Fact]
    public void ATargetLimitedModule_IsOnOnlyWhereItIsListed()
    {
        var project = new GameProject
        {
            Modules = new Dictionary<string, bool>(StringComparer.Ordinal) { ["browser"] = true, ["particles"] = true },
            ModuleTargets = new Dictionary<string, List<string>>(StringComparer.Ordinal) { ["browser"] = ["win-x64"] },
        };

        Assert.True(project.ModulesFor("win-x64")["browser"]);
        Assert.False(project.ModulesFor("android")["browser"]);
        Assert.False(project.ModulesFor("browser-wasm")["browser"]);
        Assert.True(project.ModulesFor("android")["particles"]); // the plain switches are kept for everything else
    }

    [Fact]
    public void TheTargetsAreMatchedWhateverTheirCase()
    {
        var project = new GameProject
        {
            ModuleTargets = new Dictionary<string, List<string>>(StringComparer.Ordinal) { ["browser"] = ["WIN-X64"] },
        };

        Assert.True(project.ModulesFor("win-x64")["browser"]);
    }
}
