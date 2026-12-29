// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Tests;

public sealed class WorkspaceMemoryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-memory-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void Write(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(WorkspaceMemory.FileOf(_root))!);
        File.WriteAllText(WorkspaceMemory.FileOf(_root), text);
    }

    [Fact]
    public void ItComesBackAsItWas()
    {
        var memory = WorkspaceMemory.Load(_root); // no file yet
        (memory.Scene, memory.BottomHeight, memory.CenterTab, memory.GameScreen) = ("Scenes/Cave.brls", 300, "Script Editor", "Phone upright");
        memory.Window = new WindowPlace { X = 10, Y = 20, Width = 1200, Height = 800, Maximized = true };
        memory.Files["Script Editor"] = [new("Scripts/A.cs", 4), new("Scripts/B.cs", 9)];
        memory.Remember("Scenes/Cave.brls", new SceneCamera { X = 3f, Zoom = 2f });
        (memory.LeftFolded, memory.BottomFolded, memory.Tabs) = (true, true, ["Input"]);
        memory.Save(_root);

        var back = WorkspaceMemory.Load(_root);
        Assert.Equal(("Scenes/Cave.brls", 300d, "Script Editor", "Phone upright"), (back.Scene, back.BottomHeight, back.CenterTab, back.ChosenScreen().Name));
        Assert.Equal((10, 1200d, true), (back.Window!.X, back.Window.Width, back.Window.Maximized));
        Assert.Equal((3f, 2f), (back.CameraOf("Scenes/Cave.brls")!.X, back.CameraOf("Scenes/Cave.brls")!.Zoom));
        Assert.Null(back.CameraOf("Scenes/Other.brls"));
        Assert.Equal((true, true, "Input"), (back.LeftFolded, back.BottomFolded, Assert.Single(back.Tabs)));

        Directory.CreateDirectory(Path.Combine(_root, "Scripts"));
        File.WriteAllText(Path.Combine(_root, "Scripts", "B.cs"), "");
        Assert.Equal([new OpenFile(Path.Combine(_root, "Scripts", "B.cs"), 9)], back.FilesOf("Script Editor", _root)); // A is gone
        Assert.Empty(back.FilesOf("Animator", _root));
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{ "windows": null, "files": { "X": null, "Y": [null, { "file": "" }] }, "cameras": { "a": null, "b": { "zoom": 0 } }, "bottomHeight": -5, "tabs": null, "window": { "width": 0 }, "gameScreen": "Watch" }""")]
    public void ADamagedFile_IsAnEmptyMemory(string text)
    {
        Write(text);
        var memory = WorkspaceMemory.Load(_root);
        Assert.Empty(memory.Windows);
        Assert.Empty(memory.Cameras);
        Assert.Empty(memory.FilesOf("Y", _root));
        Assert.Equal((null, null, GameScreen.Free), (memory.BottomHeight, memory.Window, memory.ChosenScreen()));
        memory.Save(_root);
    }

    [Fact]
    public void AFileFromBeforePanelsFolded_IsReadAsItWas()
    {
        Write("""{ "leftWidth": 300, "bottomHeight": 260, "centerTab": "Input" }""");
        var memory = WorkspaceMemory.Load(_root);
        Assert.Equal((300d, 260d, "Input", false, false), (memory.LeftWidth, memory.BottomHeight, memory.CenterTab, memory.LeftFolded, memory.BottomFolded));
        Assert.Empty(memory.Tabs);
    }

    [Fact]
    public void AWindowOnAScreenThatIsGone_IsNotPutThere()
    {
        var window = new WindowPlace { X = 2000, Y = 100, Width = 1500, Height = 900 };
        Assert.Null(window.On([(0, 0, 1920, 1080, 1d)]));
        Assert.Null(window.On([]));
        Assert.Equal((2000, 1500d), (window.On([(0, 0, 1920, 1080, 1d), (1920, 0, 1920, 1080, 1d)])!.X, window.Width));
        var smaller = window.On([(1920, 0, 1280, 720, 1.25d)])!; // the second screen is a smaller one now
        Assert.Equal((1024d, 576d), (smaller.Width, smaller.Height));
    }

    [Fact]
    public void OnlyTheScenesLookedAtLast_AreRemembered()
    {
        var memory = new WorkspaceMemory();
        for (var i = 0; i < 60; i++)
        {
            memory.Remember($"{i}", new SceneCamera());
            memory.Remember("0", new SceneCamera { X = i });
        }

        memory.Remember("bad", new SceneCamera { X = float.NaN });
        Assert.Equal((50, 59f), (memory.Cameras.Count, memory.CameraOf("0")!.X));
        Assert.Null(memory.CameraOf("1"));
        Assert.Null(memory.CameraOf("bad"));
    }
}
