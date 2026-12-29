// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell;
using Borealise.Engine.Editor.Shell.Docking;

namespace Borealise.Engine.Editor.Tests;

public sealed class ShellFitTests
{
    [Theory]
    [InlineData(1920, 1080, 1200, 660, false)]
    [InlineData(1366, 768, 700, 330, false)]
    [InlineData(1280, 720, 640, 330, false)]
    [InlineData(1080, 1920, 480, 1500, false)]
    [InlineData(960, 540, 480, 240, true)]
    public void TheSceneComesFirst(double width, double height, double sceneWidth, double sceneHeight, bool bottomFolded)
    {
        var panels = ShellFit.Of(width, height, new PanelWishes());
        var scene = ShellFit.Scene(width, height, panels);
        Assert.True(scene.Width >= sceneWidth && scene.Height >= sceneHeight, $"{scene} with {panels}");
        Assert.Equal(bottomFolded, panels.BottomFolded);
        Assert.True(panels.Right >= ShellFit.LeastRight);
    }

    [Fact]
    public void ASmallWindowShowsLessOfAWish_AndALargeOneAllOfItAgain()
    {
        var wishes = new PanelWishes(640, 640, 500);
        var large = ShellFit.Of(1920, 1080, wishes);
        Assert.Equal((640d, 640d, 500d), (large.Left, large.Right, large.Bottom));

        var small = ShellFit.Of(1366, 768, wishes);
        Assert.True(small is { Left: < 640, Right: < 640, Bottom: < 500, LeftFolded: false }, $"{small}");
        Assert.True(ShellFit.Scene(1366, 768, small) is { Width: >= 478, Height: >= 239 });
        Assert.Equal(large, ShellFit.Of(1920, 1080, wishes));
    }

    [Fact]
    public void WhatIsFoldedStaysSo_WhileAGamePlays()
    {
        Assert.False(ShellFit.Of(960, 540, new PanelWishes(), folds: (false, false)).BottomFolded);
        Assert.True(ShellFit.Of(1920, 1080, new PanelWishes(), folds: (false, true)).BottomFolded);
        Assert.True(ShellFit.Of(1920, 1080, new PanelWishes(LeftFolded: true)).LeftFolded); // by hand: whatever the room
    }

    [Fact]
    public void AWindowThatWasNeverHere_IsMaximizedOnASmallScreen()
    {
        Assert.False(WindowPlace.First(1600, 950, (1920, 1040, 1)).Maximized);
        Assert.True(WindowPlace.First(1600, 950, (1366, 728, 1)) is { Maximized: true, Width: < 1366, Height: < 728 });
        Assert.True(WindowPlace.First(1600, 950, (1920, 1040, 1.5)).Maximized); // 1280x693 of its points
    }

    [Fact]
    public void EveryToolIsOnTheBarOrInItsMenu_AndSavingStays()
    {
        ToolWidth[] tools = [new(34, 34, ToolFit.Always), new(34, 34, 5), new(260, 100, 3), new(0, 0, 1), new(34, 34, 5), new(80, 30, 1)];
        double all = tools.Sum(t => t.Full);
        for (var room = 60; room < 500; room++)
        {
            var widths = ToolFit.Of(tools, room, 26);
            Assert.NotNull(widths[0]);
            Assert.True(widths.Sum(w => w ?? 0) + (widths.Contains(null) ? 26 : 0) <= room + 0.01, $"{room}: {string.Join(' ', widths)}");
            Assert.Equal(room >= all, widths.SequenceEqual(tools.Select(t => (double?)t.Full))); // nothing gives way that need not
        }

        Assert.Equal([34, 34, 100, 0, 34, 30], ToolFit.Of(tools, 232, 26)); // a field gets narrower before a tool goes
        Assert.Equal([34, 34, null, 0, null, null], ToolFit.Of(tools, 100, 26)); // the last of equals first
    }

    [Theory]
    [InlineData("Undo (Ctrl+Z)", "Undo")]
    [InlineData("Grid: lines behind the scene", "Grid")]
    [InlineData("Align the view with the main camera", "Align the view with the main camera")]
    [InlineData("Mute", "Mute")]
    [InlineData(null, "")]
    public void ATooltipBeginsWithTheToolsName(string? tip, string word) => Assert.Equal(word, ToolBar.Word(tip));

    [Fact]
    public void AToolHasATab_WhenAFileIsOpenOrItWasChosen()
    {
        Assert.False(CenterTabs.HasTab(files: false, chosen: false, front: false, surfacesOnly: false));
        Assert.True(CenterTabs.HasTab(files: true, chosen: false, front: false, surfacesOnly: false));
        Assert.True(CenterTabs.HasTab(files: false, chosen: true, front: false, surfacesOnly: false));
        Assert.False(CenterTabs.HasTab(files: true, chosen: true, front: true, surfacesOnly: true)); // the test layout

        Assert.Equal("Input", CenterTabs.TabName("Input", []));
        Assert.Equal("Animator: Hero", CenterTabs.TabName("Animator", [new("/x/Hero.brlsanim", 0)]));
        Assert.Equal("Script Editor (2)", CenterTabs.TabName("Script Editor", [new("a.cs", 0), new("b.cs", 0)]));
    }

    [Fact]
    public void TheKeysAreTheGames_OnlyInItsTabWhileItPlays()
    {
        Assert.True(EditorApp.GameHasKeys(playing: true, ShellSurface.Game, engineFocused: true));
        Assert.False(EditorApp.GameHasKeys(playing: false, ShellSurface.Game, engineFocused: true));
        Assert.False(EditorApp.GameHasKeys(playing: true, ShellSurface.Scene, engineFocused: true));
        Assert.False(EditorApp.GameHasKeys(playing: true, ShellSurface.Game, engineFocused: false));
        Assert.NotEqual(ShellToolbar.PlayIcon(playing: false), ShellToolbar.PlayIcon(playing: true));
    }

    [Fact]
    public void WordsFollowTheirNumber()
    {
        Assert.Equal(["0 components", "1 component", "2 components"], [Words.Count(0, "component"), Words.Count(1, "component"), Words.Count(2, "component")]);
        Assert.Equal("Player.cs", Words.ShortFile("Player.cs", 12));
        Assert.Equal("Enemy\u2026ler.cs", Words.ShortFile("EnemySpawnController.cs", 12));
        Assert.Equal("e\u0301e\u0301\u2026e\u0301e\u0301e\u0301.a", Words.ShortFile(string.Concat(Enumerable.Repeat("e\u0301", 9)) + ".a", 8)); // no accent without its letter
        Assert.DoesNotContain('\uFFFD', new System.Text.UTF8Encoding().GetString(System.Text.Encoding.UTF8.GetBytes(Words.ShortFile("\U0001F600\U0001F601\U0001F602\U0001F603\U0001F604\U0001F605\U0001F606\U0001F607", 5))));
    }
}
