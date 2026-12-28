// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Assets;
using Borealise.Engine.Bundles;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build.Tests;

/// <summary>Tile sets as files of a project: imported, and packed with the sheet they name.</summary>
public sealed class TileSetTests : IDisposable
{
    private const string Sheet = "7e550000-0000-4000-8000-000000000001";
    private const string Set = "7e550000-0000-4000-8000-000000000002";
    private const string Prefab = "7e550000-0000-4000-8000-000000000003";
    private readonly string _root = Directory.CreateTempSubdirectory("brls-tileset-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void Write(string path, string content, string? guid = null)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        if (guid is not null)
        {
            File.WriteAllText(full + ".meta", $$"""{ "schemaVersion": 1, "guid": "{{guid}}", "settings": {} }""");
        }
    }

    private static AssetImportContext Import(string text)
    {
        var context = new AssetImportContext("Ground.brlstiles", System.Text.Encoding.UTF8.GetBytes(text), []);
        new TileSetImporter().Import(context);
        return context;
    }

    [Fact]
    public void ATileSet_NamesItsSheet_AndSaysWhatIsWrong()
    {
        var good = Import($$"""{ "schemaVersion": 1, "texture": "asset:{{Sheet}}", "tileWidth": 8, "tileHeight": 8, "tiles": [ { "tile": 2, "shape": "slopeUp" } ] }""");
        Assert.Empty(good.Errors);
        Assert.Equal([Guid.Parse(Sheet)], good.Dependencies);
        Assert.Equal(("8 x 8", "1"), (good.Properties["tileSize"], good.Properties["shapes"]));

        Assert.NotEmpty(Import("""{ "schemaVersion": 1, "tiles": [ { "tile": 2, "shape": "round" } ] }""").Errors);
        Assert.NotEmpty(Import("{ not json").Errors);
    }

    [Fact]
    public void ABundle_TakesTheTileSetOfAMap_AndItsSheet()
    {
        Write("Game.brlsproj", """{ "schemaVersion": 2, "name": "Game", "profile": "2d", "startupScene": "Main.brls" }""");
        Write("Assets/Main.brls", """{ "schemaVersion": 3, "name": "Main", "gameObjects": [] }""", "7e550000-0000-4000-8000-0000000000ff");
        Write("Assets/Art/Sheet.png", "not decoded by the builder", Sheet);
        Write("Assets/Art/Ground.brlstiles", $$"""{ "schemaVersion": 1, "texture": "asset:{{Sheet}}" }""", Set);
        Write("Assets/Level.brlsprefab", $$"""
            { "schemaVersion": 3, "name": "Level", "gameObjects": [ { "id": "{{Guid.NewGuid()}}", "name": "Level", "active": true, "parent": null,
              "components": [ { "type": "Borealise.Engine.Tilemap", "id": "{{Guid.NewGuid()}}", "enabled": true, "data": { "tileSet": "asset:{{Set}}" } } ] } ] }
            """, Prefab);

        var result = BundleBuilder.Build(GameProject.Load(Path.Combine(_root, "Game.brlsproj")), new BundleRequest("Assets/Level.brlsprefab", "game.world", "Level", Path.Combine(_root, "out")));

        Assert.NotNull(result.File);
        using var bundle = ContentBundleFile.Open(result.File, new ContentBundlePolicy { Kind = "game.world" });
        Assert.Equal(["Art/Ground.brlstiles", "Art/Sheet.png", "Level.brlsprefab"], bundle.Assets.Select(a => a.Path).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ABundle_TakesTheClipsOfASpriteController_AndTheirSheet()
    {
        const string clip = "7e550000-0000-4000-8000-000000000004";
        Write("Game.brlsproj", """{ "schemaVersion": 2, "name": "Game", "profile": "2d", "startupScene": "Main.brls" }""");
        Write("Assets/Main.brls", """{ "schemaVersion": 3, "name": "Main", "gameObjects": [] }""", "7e550000-0000-4000-8000-0000000000ff");
        Write("Assets/Sheet.png", "not decoded by the builder", Sheet);
        Write("Assets/Walk.brlsanim", $$"""{ "schemaVersion": 1, "texture": "asset:{{Sheet}}", "frameWidth": 8, "frameHeight": 8, "columns": 2, "frames": [0, 1] }""", clip);
        Write("Assets/Hero.brlsanimator", $$"""{ "schemaVersion": 1, "states": [ { "name": "Walk", "clip": "asset:{{clip}}" } ] }""", Set);
        Write("Assets/Hero.brlsprefab", $$"""
            { "schemaVersion": 3, "name": "Hero", "gameObjects": [ { "id": "{{Guid.NewGuid()}}", "name": "Hero", "active": true, "parent": null,
              "components": [ { "type": "Borealise.Engine.SpriteAnimatorController", "id": "{{Guid.NewGuid()}}", "enabled": true, "data": { "controller": "asset:{{Set}}" } } ] } ] }
            """, Prefab);

        var result = BundleBuilder.Build(GameProject.Load(Path.Combine(_root, "Game.brlsproj")), new BundleRequest("Assets/Hero.brlsprefab", "game.world", "Hero", Path.Combine(_root, "out")));

        Assert.NotNull(result.File);
        using var bundle = ContentBundleFile.Open(result.File, new ContentBundlePolicy { Kind = "game.world" });
        Assert.Equal(["Hero.brlsanimator", "Hero.brlsprefab", "Sheet.png", "Walk.brlsanim"], bundle.Assets.Select(a => a.Path).Order(StringComparer.Ordinal));
    }
}
