// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using Borealise.Engine.Editor.Panels;
using Borealise.Engine.Editor.Shell.Assets;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Tests;

public sealed class ShellProjectTests
{
    [Fact]
    public void PathsJoinUnderTheRootWithoutALeadingSlash()
    {
        Assert.Equal("a.png", ProjectActions.Combine("", "a.png"));
        Assert.Equal("Textures/a.png", ProjectActions.Combine("Textures", "a.png"));
    }

    [Fact]
    public void BuildOutputIsLeftOutOfTheScriptsTree()
    {
        Assert.True(ProjectActions.IsBuildOutput("C:/Game/Scripts/obj"));
        Assert.True(ProjectActions.IsBuildOutput("bin"));
        Assert.False(ProjectActions.IsBuildOutput("C:/Game/Scripts/Gameplay"));
    }

    [Fact]
    public void TextAssetsAndScriptFilesOpenAsText()
    {
        Assert.True(new ProjectEntry("a.json", "a.json", false, false, Guid.NewGuid(), AssetTypes.Json).IsText);
        Assert.True(new ProjectEntry("Player.cs", "C:/Game/Scripts/Player.cs", false, true).IsText);
        Assert.False(new ProjectEntry("a.png", "a.png", false, false, Guid.NewGuid(), AssetTypes.Texture).IsText);
        Assert.Equal(Icons.FileCode, new ProjectEntry("Player.cs", "C:/Game/Scripts/Player.cs", false, true).Icon);
    }
}
