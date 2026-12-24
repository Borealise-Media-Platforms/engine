// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-24.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Hub;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Editor.Tests;

public sealed class CopyAndHubTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-copies-").FullName;
    private readonly EditorSession _session;

    public CopyAndHubTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets", "Scenes"));
        File.WriteAllText(Path.Combine(_root, "Assets", "Scenes", "Main.brls"), """{ "schemaVersion": 2, "name": "Main", "gameObjects": [] }""");
        File.WriteAllText(Path.Combine(_root, "Game.brlsproj"), """{ "schemaVersion": 1, "name": "Game", "startupScene": "Scenes/Main.brls" }""");
        _session = new EditorSession(GameProject.Load(_root), Build.EngineModuleSet.CreateRegistry());
        _session.OpenScene("Scenes/Main.brls");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void ACopy_StandsBesideTheOriginal_WithItsChildren_UnderANameOfItsOwn()
    {
        var room = _session.Scene.CreateGameObject("Room");
        var coin = _session.Scene.CreateGameObject("Coin", room.Transform);
        coin.Transform.LocalPosition = new Mathematics.Vector3(3f, 4f, 0f);
        _session.Scene.CreateGameObject("Shine", coin.Transform).AddComponent<SpriteRenderer>();
        var text = _session.Serializer.SerializePrefab(coin);

        var copy = ObjectCopies.Paste(_session, _session.Scene, text, coin);
        Assert.Equal(("Coin 1", room.Transform, coin.Transform.LocalPosition), (copy.Name, copy.Transform.Parent, copy.Transform.LocalPosition));
        Assert.NotNull(copy.Transform.Children[0].GameObject.GetComponent<SpriteRenderer>());
        Assert.NotEqual(coin.Id, copy.Id);
        Assert.Equal("Coin 2", ObjectCopies.Paste(_session, _session.Scene, _session.Serializer.SerializePrefab(copy), copy).Name);

        _session.Scene.Destroy(coin); // cut, then pasted with nothing selected
        Assert.Null(ObjectCopies.Paste(_session, _session.Scene, text, null).Transform.Parent);
    }

    [Theory]
    [InlineData("  \"/home/me/My Game\" ", "/home/me/My Game")]
    [InlineData("file:///home/me/My%20Game", "/home/me/My Game")]
    [InlineData(null, "")]
    public void APastedPath_IsTakenAsPeopleHaveIt(string? pasted, string path) => Assert.Equal(path, HubWindow.Clean(pasted).Replace('\\', '/'));

    [Fact]
    public void Home_IsWritten_AsATilde() => Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "games"), Path.GetFullPath(HubWindow.Clean("~/games")));
}
