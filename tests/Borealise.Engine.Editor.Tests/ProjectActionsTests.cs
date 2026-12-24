// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Editor.Panels;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Assets;
using Borealise.Engine.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace Borealise.Engine.Editor.Tests;

/// <summary>What the Project panel does to files and folders, in a folder with a space and Polish letters.</summary>
public sealed class ProjectActionsTests : IDisposable
{
    private readonly string _root = Path.Combine(Directory.CreateTempSubdirectory("brls-actions-").FullName, "Moja Żółta gra");
    private readonly EditorSession _session;
    private readonly ProjectActions _actions;

    public ProjectActionsTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets", "Scenes"));
        Directory.CreateDirectory(Path.Combine(_root, "Scripts"));
        File.WriteAllText(Path.Combine(_root, "Assets", "Scenes", "Main.brls"), """{ "schemaVersion": 2, "name": "Main", "gameObjects": [] }""");
        File.WriteAllText(Path.Combine(_root, "Game.brlsproj"), """{ "schemaVersion": 1, "name": "Game", "startupScene": "Scenes/Main.brls" }""");
        _session = new EditorSession(GameProject.Load(_root), Build.EngineModuleSet.CreateRegistry());
        _session.OpenScene("Scenes/Main.brls");
        _actions = new ProjectActions(new EditorContext
        {
            Session = _session, Logger = NullLogger.Instance, // the actions use no more
            Window = null!, Device = null!, Renderer = null!, Resources = null!, SceneRenderer = null!, ImGui = null!, GameUI = null!, PlayMode = null!, Logs = null!, DiagnosticsSettings = null!, LogHub = null!,
        });
    }

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_root)!, recursive: true);

    [Theory]
    [InlineData("goal.png", "coin", "coin.png")]
    [InlineData("goal.png", " coin.PNG ", "coin.png")]
    [InlineData("goal.png", "coin v1.2", "coin v1.2.png")]
    [InlineData("", "Dźwięki", "Dźwięki")]
    [InlineData("goal.png", ".png", null)]
    [InlineData("goal.png", "../up", null)]
    [InlineData("", "..", null)]
    [InlineData("", "a\\b", null)]
    public void ARenamedFile_StaysOfItsKind(string name, string typed, string? expected) => Assert.Equal(expected, ProjectActions.NewName(name, typed));

    [Fact]
    public void AFolder_IsRenamedWithItsAssets_WhichKeepTheirIds()
    {
        var first = _actions.CreateFolder("")!;
        Assert.Equal("New Folder", first);
        Assert.Equal("New Folder 1", _actions.CreateFolder(""));
        var note = _session.Assets.WriteText("New Folder/note.txt", "hej");
        Assert.True(_actions.RenameFolder(first, "Dźwięki i muzyka"));
        Assert.Equal("Dźwięki i muzyka/note.txt", _session.Assets.Get(note)!.Path);
        Assert.False(_actions.RenameFolder("Dźwięki i muzyka", "New Folder 1")); // there is one already
        Assert.True(_actions.DeleteFolder("Dźwięki i muzyka"));
        Assert.Null(_session.Assets.Get(note));
        Assert.Throws<ArgumentException>(() => _actions.DeleteFolder("")); // that would be Assets
    }

    [Fact]
    public void ScriptsAreRenamedAndDeleted_ButNotTheirProject()
    {
        var file = Path.Combine(_actions.ScriptsRoot!, "Player.cs");
        File.WriteAllText(file, "class Player;");
        Assert.True(_actions.RenameScript(file, "Gracz.cs"));
        Assert.True(_actions.DeleteScript(Path.Combine(_actions.ScriptsRoot!, "Gracz.cs")));
        Assert.Empty(Directory.GetFiles(_actions.ScriptsRoot!));
        Assert.True(ProjectMenus.CanChange(new ProjectEntry("Player.cs", file, false, InScripts: true)));
        Assert.False(ProjectMenus.CanChange(new ProjectEntry("Game.Scripts.csproj", "x", false, InScripts: true)));
        Assert.True(ProjectMenus.CanChange(new ProjectEntry("Textures", "Textures", IsFolder: true, InScripts: false)));
    }
}
