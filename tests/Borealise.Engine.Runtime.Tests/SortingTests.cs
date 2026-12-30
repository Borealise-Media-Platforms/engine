// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Assets;
using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Tests;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.World2D.Rendering;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Runtime.Tests;

/// <summary>What is drawn over what in 2D, and sprites that are cut by their border or repeated.</summary>
[Collection(nameof(RuntimeStatics))]
public sealed class SortingTests : IDisposable
{
    private const int Behind = 7, Actors = 9;
    private readonly string _root = Directory.CreateTempSubdirectory("brls-sorting-").FullName;
    private readonly FakeGraphicsDevice _device = new();
    private readonly AssetDatabase _assets;
    private readonly ResourceCache _resources;
    private readonly Guid _sheet;
    private readonly Scene _scene = new();
    private readonly Camera _camera;

    public SortingTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets"));
        using (var file = File.Create(Path.Combine(_root, "Assets", "sheet.png")))
        {
            new StbImageWriteSharp.ImageWriter().WritePng(new byte[64 * 32 * 4], 64, 32, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, file);
        }

        _assets = AssetDatabase.OpenForEditing(Path.Combine(_root, "Assets"), Path.Combine(_root, "Library"));
        _sheet = _assets.Assets.Single().Guid;
        Assert.Empty(_assets.UpdateSettings(_sheet, new JObject
        {
            ["pixelsPerUnit"] = 16,
            ["sprites"] = JArray.Parse("""[{ "id": "panel", "name": "Panel", "rect": [16, 8, 32, 16], "border": [4, 3, 2, 1] }, { "id": "tile", "name": "Tile", "rect": [16, 8, 16, 16] }]"""),
        }));
        _resources = new ResourceCache(_device, _assets, NullLogger.Instance);
        _camera = _scene.CreateGameObject("Camera").AddComponent<Camera>();
        _camera.OrthographicSize = 10f;
        _scene.SortingLayers = new SortingLayers([new(Behind, "Behind"), new(0, "Default"), new(Actors, "Actors", SortByY: true)]);
    }

    public void Dispose()
    {
        _resources.Dispose();
        _device.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>Every sprite has its own red, which says what was drawn when.</summary>
    private SpriteRenderer Sprite(float red, float y = 0f, int layer = 0, int order = 0, Transform? parent = null)
    {
        var sprite = _scene.CreateGameObject($"{red}", parent).AddComponent<SpriteRenderer>();
        sprite.Transform.LocalPosition = new Vector2(0f, y);
        (sprite.Texture, sprite.Color, sprite.SortingLayer, sprite.SortingOrder) = (new AssetRef(_sheet), new Color(red / 10f, 0f, 0f), layer, order);
        return sprite;
    }

    private List<SpriteVertex[]> Quads()
    {
        using var renderer = new Renderer2D(_device);
        using var scenes = new SceneRenderer(renderer, _resources, NullLogger.Instance, ModuleIntegration.CreatePasses([new World2DModule()], renderer, _resources, NullLoggerFactory.Instance));
        _device.Draws.Clear();
        _device.VerticesAtDraw.Clear();
        scenes.RenderView(_scene, SceneRenderer.CreateView(_camera, 640, 640), Color.Black);
        return [.. _device.VerticesAtDraw.SelectMany(v => v.Chunk(4))];
    }

    private int[] Drawn() => [.. Quads().Select(q => (int)MathF.Round((q[0].Color & 255) / 25.5f))];

    [Fact]
    public void TheLayerDecidesBeforeTheOrder_AndItsPlaceInTheListIsWhatCounts()
    {
        Sprite(1, layer: Actors, order: -5);
        Sprite(2, order: 100);
        Sprite(3, layer: Behind, order: 40000); // too far: counts as the last of its layer
        Sprite(4, layer: 12345, order: 101);    // a layer that is gone is Default
        Assert.Equal([3, 2, 4, 1], Drawn());

        _scene.SortingLayers = new SortingLayers([new(Actors, "Actors"), new(0, "Default"), new(Behind, "Behind")]);
        Assert.Equal([1, 2, 4, 3], Drawn());
    }

    [Fact]
    public void WithDefaultAlone_TheOrderIsWhatItAlwaysWas()
    {
        _scene.SortingLayers = new SortingLayers();
        Sprite(1, order: 90000);
        Sprite(2, order: 80000, y: -3f);
        Sprite(3, order: 80000, y: 3f); // no layer sorts by Y: the later one is over
        Assert.Equal([2, 3, 1], Drawn());
    }

    [Fact]
    public void OnALayerSortedByY_TheLowerIsInFront_AndEqualsKeepTheirPlace()
    {
        var one = Sprite(1, y: 1f, layer: Actors);
        Sprite(2, y: 0f, layer: Actors);
        Sprite(3, y: 0f, layer: Actors);
        Sprite(4, y: 5f, layer: Actors, order: 1); // the order still comes first
        Assert.Equal([1, 2, 3, 4], Drawn());

        one.Transform.LocalPosition = new Vector2(0f, -1f); // walks past them
        Assert.Equal([2, 3, 1, 4], Drawn());

        one.SortingOffset = 2f; // its feet are above its position
        Assert.Equal([1, 2, 3, 4], Drawn());
    }

    [Fact]
    public void NothingGetsBetweenThePartsOfAGroup()
    {
        var hero = _scene.CreateGameObject("Hero");
        var group = hero.AddComponent<SortingGroup2D>();
        group.SortingLayer = Actors;
        Sprite(1, layer: Actors, order: 3, parent: hero.Transform); // a hat, over the body
        Sprite(2, y: -4f, order: 1, parent: hero.Transform);
        Sprite(3, y: 0f, layer: Actors);
        Assert.Equal([2, 1, 3], Drawn());

        hero.Transform.Position = new Vector2(0f, -1f);
        Assert.Equal([3, 2, 1], Drawn());

        group.Enabled = false; // each part for itself
        Assert.Equal([2, 3, 1], Drawn());
    }

    [Fact]
    public void AWallOfTiles_IsBeforeWhoStandsBehindIt_AndBehindWhoStandsBefore()
    {
        var tilemap = _scene.CreateGameObject("Wall").AddComponent<Tilemap>();
        (tilemap.Texture, tilemap.TileWidth, tilemap.TileHeight, tilemap.Columns) = (new AssetRef(_sheet), 16, 16, 4);
        (tilemap.Color, tilemap.SortingLayer) = (new Color(0.9f, 0f, 0f), Actors);
        tilemap.SetTile(0, 0, 0);
        tilemap.SetTile(0, 2, 0);
        Sprite(1, y: 1f, layer: Actors);
        Sprite(2, y: -1f, layer: Actors);
        Assert.Equal([9, 1, 9, 2], Drawn());
    }

    [Fact]
    public void ASlicedSprite_KeepsItsCorners_AtAnySize_TurnedOrFlipped()
    {
        var sprite = Sprite(1);
        (sprite.Texture, sprite.DrawMode) = (new AssetRef(_sheet, "sprite/panel"), SpriteDrawMode.Sliced);
        foreach (var width in (float[])[2f, 5f, 8f])
        {
            sprite.Size = new Vector2(width, 3f);
            var quads = Quads();
            Assert.Equal(9, quads.Count);
            var corner = quads.Single(q => Texels(q) == new Rect(16, 8, 4, 3)); // top left
            Assert.Equal((-width / 2f, 1.5f), (corner.Min(v => v.Position.X), corner.Max(v => v.Position.Y)));
            Assert.Equal((0.25f, 3f / 16f), (Wide(corner), corner.Max(v => v.Position.Y) - corner.Min(v => v.Position.Y)));
        }

        sprite.FlipX = true;
        var flipped = Quads().Single(q => Texels(q) == new Rect(16, 8, 4, 3));
        Assert.Equal(4f, flipped.Max(v => v.Position.X), 1e-4f);

        sprite.Border = new Vector4(8, 0, 8, 0); // its own over that of the picture
        Assert.Equal(3, Quads().Count);

        sprite.Size = new Vector2(0.5f, 3f); // too small for the ends: they share what there is, nothing is left between
        Assert.Equal([0.25f, 0.25f], Quads().Select(Wide));
    }

    [Fact]
    public void ATiledSprite_RepeatsItsPicture_ButNotWhereNobodyLooks_AndNotWithoutEnd()
    {
        var sprite = Sprite(1);
        (sprite.Texture, sprite.DrawMode, sprite.Size) = (new AssetRef(_sheet, "sprite/tile"), SpriteDrawMode.Tiled, new Vector2(2.5f, 1f));
        sprite.Pivot = Vector2.Zero;
        var quads = Quads();
        Assert.Equal([1f, 1f, 0.5f], quads.Select(q => MathF.Round(Wide(q), 3)));
        Assert.All(quads, q => Assert.True(Texels(q) is { X: > 16f, Y: > 8f } t && t.Max.X < 32f && t.Max.Y < 24f, "a neighbour in the sheet shows"));

        sprite.Size = new Vector2(5000f, 1f);
        Assert.InRange(Quads().Count, 5, 25);

        (sprite.Pivot, sprite.Size) = (new Vector2(0.5f, 0.5f), new Vector2(5000f, 5000f));
        _camera.OrthographicSize = 1000f;
        Assert.Single(Quads()); // stretched instead
    }

    [Fact]
    public void APictureFarFromItsPivot_IsDrawnWhenItIsInView()
    {
        var sprite = Sprite(1);
        (sprite.Pivot, sprite.Size) = (new Vector2(-29.5f, 0.5f), Vector2.One);
        sprite.Transform.Position = new Vector2(-30f, 0f); // the picture itself is in the middle
        Assert.Single(Quads());
        sprite.Transform.Position = new Vector2(60f, 0f);
        Assert.Empty(Quads());
    }

    [Fact]
    public void ALight_ReachesOnlyItsLayers()
    {
        var light = _scene.CreateGameObject("Light").AddComponent<Light2D>();
        Assert.Equal((int.MinValue, int.MaxValue), light.Reach);
        (light.AllOrders, light.WholeLayers, light.FromLayer, light.ToLayer) = (false, true, 0, 0);
        bool Lights(int layer, int order) => light.Reach is var (from, to) && _scene.SortingLayers.Place(layer, order) is var place && place >= from && place <= to;
        Assert.True(Lights(0, 99999));
        Assert.True(Lights(0, -99999));
        Assert.False(Lights(Actors, -99999));
        Assert.False(Lights(Behind, 99999));

        light.ToLayer = Behind; // the two may be named either way round
        Assert.True(Lights(Behind, 0) && Lights(0, 0) && !Lights(Actors, 0));

        (light.WholeLayers, light.FromLayer, light.ToLayer, light.FromOrder, light.ToOrder) = (false, Actors, Actors, 2, 3);
        Assert.True(Lights(Actors, 2) && !Lights(Actors, 4) && !Lights(0, 2));
    }

    [Fact]
    public void WhatIsNew_IsKeptByTheScene()
    {
        var (sprite, tilemap) = (Sprite(1, layer: Actors), _scene.CreateGameObject("Map").AddComponent<Tilemap>());
        (sprite.DrawMode, sprite.Border, sprite.Scroll, sprite.SortingOffset) = (SpriteDrawMode.Tiled, new Vector4(1, 2, 3, 4), new Vector2(0.5f, -1f), 0.25f);
        (tilemap.SortingLayer, tilemap.SortingOffset) = (Behind, 0.5f);
        var group = _scene.CreateGameObject("Group").AddComponent<SortingGroup2D>();
        (group.SortingLayer, group.SortingOrder, group.SortingOffset) = (Actors, -3, 1.5f);
        var light = _scene.CreateGameObject("Sun").AddComponent<GlobalLight2D>();
        (light.AllOrders, light.WholeLayers, light.FromLayer, light.ToLayer) = (false, true, Behind, Actors);

        var serializer = new SceneSerializer(World2DComponents.Register(ComponentRegistry.CreateDefault()));
        var result = serializer.Deserialize(serializer.Serialize(_scene), "Sorting.brls");
        Assert.Empty(result.Diagnostics);
        var (one, map) = (result.Scene.Find("1")!.GetComponent<SpriteRenderer>()!, result.Scene.Find("Map")!.GetComponent<Tilemap>()!);
        Assert.Equal((Actors, SpriteDrawMode.Tiled, new Vector4(1, 2, 3, 4), new Vector2(0.5f, -1f), 0.25f), (one.SortingLayer, one.DrawMode, one.Border, one.Scroll, one.SortingOffset));
        Assert.Equal((Behind, 0.5f), (map.SortingLayer, map.SortingOffset));
        var hero = result.Scene.Find("Group")!.GetComponent<SortingGroup2D>()!;
        Assert.Equal((Actors, -3, 1.5f), (hero.SortingLayer, hero.SortingOrder, hero.SortingOffset));
        var sun = result.Scene.Find("Sun")!.GetComponent<GlobalLight2D>()!;
        Assert.Equal((false, true, Behind, Actors), (sun.AllOrders, sun.WholeLayers, sun.FromLayer, sun.ToLayer));
    }

    private static float Wide(SpriteVertex[] quad) => quad.Max(v => v.Position.X) - quad.Min(v => v.Position.X);

    private static Rect Texels(SpriteVertex[] quad) => Rect.FromMinMax(
        new Vector2(quad.Min(v => v.TexCoord.X) * 64f, quad.Min(v => v.TexCoord.Y) * 32f), new Vector2(quad.Max(v => v.TexCoord.X) * 64f, quad.Max(v => v.TexCoord.Y) * 32f));
}
