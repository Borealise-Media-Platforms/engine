// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Panels;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace Borealise.Engine.Editor.Tests;

/// <summary>Files copied into the project from elsewhere, several moved at once, and copies made of them.</summary>
public sealed class ProjectFilesTests : IDisposable
{
    private readonly string _place = Directory.CreateTempSubdirectory("brls-files-").FullName;
    private readonly string _root;
    private readonly string _assets;
    private readonly string _desktop;
    private readonly EditorSession _session;
    private readonly ProjectActions _actions;

    public ProjectFilesTests()
    {
        _root = Path.Combine(_place, "Moja Żółta gra");
        _assets = Path.Combine(_root, "Assets");
        _desktop = Path.Combine(_place, "Pulpit");
        Directory.CreateDirectory(_desktop);
        Write(Path.Combine(_assets, "Scenes", "Main.brls"), """{ "schemaVersion": 2, "name": "Main", "gameObjects": [] }""");
        Write(Path.Combine(_root, "Game.brlsproj"), """{ "schemaVersion": 1, "name": "Game", "startupScene": "Scenes/Main.brls" }""");
        _session = new EditorSession(GameProject.Load(_root), Build.EngineModuleSet.CreateRegistry());
        _actions = new ProjectActions(new EditorContext
        {
            Session = _session, Logger = NullLogger.Instance, // the actions use no more
            Window = null!, Device = null!, Renderer = null!, Resources = null!, SceneRenderer = null!, ImGui = null!, GameUI = null!, PlayMode = null!, Logs = null!, DiagnosticsSettings = null!, LogHub = null!,
        });
    }

    public void Dispose() => Directory.Delete(_place, recursive: true);

    private static string Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private (IReadOnlyList<string> Copied, IReadOnlyList<string> Problems) Import(TakenPlaces answer, string folder, params string[] sources)
    {
        var plan = FileImport.Plan(sources, folder);
        var (copied, problems) = plan.Run(answer, id => _session.Assets.Get(id) is not null, Path.Combine(_root, "Library", "Trash"));
        _session.Assets.Refresh();
        return (copied, [.. plan.Problems, .. problems]);
    }

    private Guid Id(string path) => _session.Assets.TryGetGuid(path, out var guid) ? guid : Guid.Empty;

    [Theory]
    [InlineData("coin.txt", "coin 1.txt")]
    [InlineData("coin 1.txt", "coin 2.txt")]
    [InlineData("level 9 b.txt", "level 9 b 1.txt")]
    [InlineData("v1.2 notes", "v1.2 notes 1")]
    public void ACopy_IsCalledWithTheNextNumber(string name, string expected) =>
        Assert.Equal(expected, Path.GetFileName(ProjectFiles.Duplicate(Write(Path.Combine(_assets, name), "x"))));

    [Fact]
    public void ACopy_KeepsTheSettings_AndGetsAnIdentityOfItsOwn()
    {
        _session.Assets.WriteText("Notes/a.txt", "hej");
        var old = Id("Notes/a.txt");
        var meta = Path.Combine(_assets, "Notes", "a.txt.meta");
        File.WriteAllText(meta, File.ReadAllText(meta).Replace("{", """{ "alwaysInclude": true,""", StringComparison.Ordinal));
        Assert.Equal(["Notes 1"], _actions.Duplicate(["Notes", "Notes/a.txt"])); // the file goes with its folder, once
        _session.Assets.Refresh();
        Assert.Equal(old, Id("Notes/a.txt"));
        Assert.NotEqual(old, Id("Notes 1/a.txt"));
        Assert.NotEqual(Guid.Empty, Id("Notes 1/a.txt"));
        Assert.Contains("alwaysInclude", File.ReadAllText(Path.Combine(_assets, "Notes 1", "a.txt.meta")), StringComparison.Ordinal);
    }

    [Fact]
    public void AFolderFromTheDesktop_ComesWithWhatIsInIt_ButNotWithLitter()
    {
        Write(Path.Combine(_desktop, "Sprites", "Hero", "run.txt"), "run");
        Write(Path.Combine(_desktop, "Sprites", ".git", "config"), "no");
        Write(Path.Combine(_desktop, "Sprites", "Thumbs.db"), "no");
        Write(Path.Combine(_desktop, "Sprites", "half.png.tmp"), "no");
        var (copied, problems) = Import(TakenPlaces.KeepBoth, _assets, Path.Combine(_desktop, "Sprites") + Path.DirectorySeparatorChar);
        Assert.Empty(problems);
        Assert.Equal([Path.Combine(_assets, "Sprites", "Hero", "run.txt")], copied);
        Assert.NotEqual(Guid.Empty, Id("Sprites/Hero/run.txt"));
        Assert.True(File.Exists(Path.Combine(_desktop, "Sprites", "Hero", "run.txt"))); // copied, not moved
    }

    [Fact]
    public void NothingIsWrittenOver_WithoutAnAnswer()
    {
        _session.Assets.WriteText("coin.txt", "old");
        var id = Id("coin.txt");
        var coin = Write(Path.Combine(_desktop, "coin.txt"), "new");
        Assert.Equal([new FileImport.Item(coin, Path.Combine(_assets, "coin.txt"))], FileImport.Plan([coin], _assets).Taken);
        Assert.Equal("old", File.ReadAllText(Path.Combine(_assets, "coin.txt"))); // a plan does nothing

        Assert.Empty(Import(TakenPlaces.Skip, _assets, coin).Copied);
        Assert.Equal([Path.Combine(_assets, "coin 1.txt")], Import(TakenPlaces.KeepBoth, _assets, coin).Copied);
        Assert.Equal(("old", "new"), (File.ReadAllText(Path.Combine(_assets, "coin.txt")), File.ReadAllText(Path.Combine(_assets, "coin 1.txt"))));

        Write(Path.Combine(_desktop, "coin.txt.meta"), $$"""{ "schemaVersion": 1, "guid": "{{Guid.NewGuid()}}" }""");
        Import(TakenPlaces.Replace, _assets, coin);
        Assert.Equal(("new", id), (File.ReadAllText(Path.Combine(_assets, "coin.txt")), Id("coin.txt"))); // the same asset for all that use it
        Assert.Empty(Directory.GetFiles(_assets, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public void TwoDroppedFilesOfOneName_BothArrive()
    {
        var (a, b) = (Write(Path.Combine(_desktop, "a", "coin.txt"), "a"), Write(Path.Combine(_desktop, "b", "coin.txt"), "b"));
        var plan = FileImport.Plan([a, b], _assets);
        Assert.Empty(plan.Taken);
        Assert.Equal(["coin.txt", "coin 1.txt"], plan.Items.Select(i => Path.GetFileName(i.Target)));
    }

    [Fact]
    public void AFileOfAnotherProject_KeepsItsIdentity_UnlessItIsTakenHere()
    {
        var theirs = Guid.NewGuid();
        var coin = Write(Path.Combine(_desktop, "coin.txt"), "x");
        Write(coin + ".meta", $$"""{ "schemaVersion": 1, "guid": "{{theirs}}" }""");
        Import(TakenPlaces.KeepBoth, _assets, coin);
        Import(TakenPlaces.KeepBoth, _assets, coin);
        Assert.Equal(theirs, Id("coin.txt"));
        Assert.NotEqual(theirs, Id("coin 1.txt"));
        Assert.NotEqual(Guid.Empty, Id("coin 1.txt"));
    }

    [Fact]
    public void WhatCannotGoThere_IsTold()
    {
        _session.Assets.WriteText("Notes/a.txt", "hej");
        Write(Path.Combine(_desktop, "Notes"), "a file where the project has a folder");
        Assert.Single(FileImport.Plan([Path.Combine(_assets, "Notes")], _assets).Problems); // it is there
        Assert.Single(FileImport.Plan([_root], _assets).Problems); // holds the folder it would go to
        Assert.Single(FileImport.Plan([Path.Combine(_desktop, "Notes")], _assets).Problems);
        Assert.Single(FileImport.Plan([Path.Combine(_desktop, "gone.txt")], _assets).Problems);
    }

    [Fact]
    public void SeveralFilesAndAFolder_MoveTogether_WithTheirIds()
    {
        _session.Assets.WriteText("a.txt", "a");
        _session.Assets.WriteText("b.txt", "b");
        _session.Assets.WriteText("Notes/c.txt", "c");
        _session.Assets.WriteText("Target/b.txt", "other");
        Guid[] ids = [Id("a.txt"), Id("Notes/c.txt"), Id("Scenes/Main.brls")];
        var problems = _actions.MoveInto(["a.txt", "b.txt", "Notes", "Notes/c.txt", "Target", "Scenes"], "Target");
        Assert.Equal(2, problems.Count); // a file of that name is there; a folder does not go into itself
        Assert.Equal(["Target/a.txt", "Target/Notes/c.txt", "Target/Scenes/Main.brls"], ids.Select(i => _session.Assets.Get(i)!.Path));
        Assert.Equal(("b", "other"), (File.ReadAllText(Path.Combine(_assets, "b.txt")), File.ReadAllText(Path.Combine(_assets, "Target", "b.txt"))));
        Assert.Equal("Target/Scenes/Main.brls", GameProject.Load(_root).StartupScene);
        Assert.Empty(_actions.MoveInto(["Target/a.txt"], "Target")); // where it is already
        Assert.Empty(_actions.MoveInto(["Target/a.txt"], ""));
        Assert.Equal("a.txt", _session.Assets.Get(ids[0])!.Path);
    }

    [Fact]
    public void SeveralFilesAreDeletedTogether()
    {
        _session.Assets.WriteText("a.txt", "a");
        _session.Assets.WriteText("Notes/c.txt", "c");
        Assert.True(_actions.Delete(["a.txt", "Notes", "Notes/c.txt"]));
        Assert.Equal(["Scenes/Main.brls"], _session.Assets.Assets.Select(a => a.Path));
        Assert.False(File.Exists(Path.Combine(_assets, "a.txt.meta")));
    }

    [Fact]
    public void ASearch_WantsEveryWord_AndKindsKnowTheirFiles()
    {
        Assert.True(AssetKind.Matches("Hero_Run_01.png", "run hero"));
        Assert.False(AssetKind.Matches("Hero_Run_01.png", "run enemy"));
        Assert.True(AssetKind.Matches("x", ""));
        Assert.True(AssetKind.All[0].Has(null));
        Assert.Equal(["Pictures"], AssetKind.All.Skip(1).Where(k => k.Has(Serialization.AssetTypes.Texture)).Select(k => k.Name));
        Assert.Equal(AssetKind.All.SelectMany(k => k.Types).Distinct().Count(), AssetKind.All.Sum(k => k.Types.Length)); // a file is of one kind
    }
}
