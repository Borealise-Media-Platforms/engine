// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.IO.Compression;
using System.Text;
using Borealise.Engine.Assets;
using Borealise.Engine.Build.ArtImport;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Build.Tests;

/// <summary>Files of Aseprite, Tiled and LDtk as they lie in a project, and what the game gets of them.</summary>
public sealed class ArtImportTests : IDisposable
{
    private static readonly Color32 Red = new(255, 0, 0), Green = new(0, 255, 0), Blue = new(0, 0, 255), None = new(0, 0, 0, 0);

    private readonly string _root = Directory.CreateTempSubdirectory("brls-art-").FullName;
    private readonly AssetDatabase _assets;

    private readonly record struct Color32(byte R, byte G, byte B, byte A = 255);

    public ArtImportTests() => _assets = AssetDatabase.OpenForEditing(Path.Combine(_root, "Assets"), Path.Combine(_root, "Library"), EngineImporters.All());

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void AnAsepriteFile_BecomesASheetAndAClipForEachTag()
    {
        // three frames of 2 x 1: red left; linked to the first; green on the right, half see-through, in a hidden group's layer blue
        Put("hero.aseprite", Aseprite(2, 1, [100, 100, 300],
        [
            [Layer("body", 0), Layer("hidden", 0, kind: 1, visible: false), Layer("notes", 1), Tags(("walk", 0, 2, 2), ("Zoë/run", 1, 1, 0)), Cel(0, 0, 0, 1, 1, Red), Cel(2, 0, 0, 2, 1, Blue, Blue)],
            [Linked(0, 0)],
            [Cel(0, 1, 0, 1, 1, Green with { A = 128 })],
        ]));
        var done = Import("hero.aseprite");
        Assert.Equal(["hero-Zoë_run.brlsanim", "hero-walk.brlsanim", "hero.png"], done.Files.Order(StringComparer.Ordinal));
        Assert.Empty(done.Notes);

        var sheet = Image.Load(Full("hero.png"));
        var walk = Clip("hero-walk.brlsanim");
        Assert.Equal((2, 1), (walk.FrameWidth, walk.FrameHeight));
        Assert.Equal([0, 1, 2], walk.Frames);
        Assert.Equal([0, 1, 2, 2, 2, 1, 0], Enumerable.Range(0, 7).Select(i => walk.FrameAt((i * 0.1f) + 0.05f))); // there and back, the last one three times as long
        Assert.Equal(10f, walk.FrameRate);
        Assert.Equal((Red, None), (At(sheet, walk, 0, 0), At(sheet, walk, 0, 1)));
        Assert.Equal(Red, At(sheet, walk, 1, 0));
        Assert.Equal((None, Green with { A = 128 }), (At(sheet, walk, 2, 0), At(sheet, walk, 2, 1)));
        Assert.Equal("point", _assets.GetSettings(Guid("hero.png")).Value<string>("filter"));

        // a second time: the same ids, and settings somebody changed stay
        var (picture, clip) = (Guid("hero.png"), Guid("hero-walk.brlsanim"));
        var settings = _assets.GetSettings(picture);
        settings["filter"] = "linear";
        _assets.UpdateSettings(picture, settings);
        var said = JObject.Parse(File.ReadAllText(Full("hero-walk.brlsanim")));
        (said["events"], said["pivot"]) = (new JObject { ["0"] = "step", ["2"] = "land" }, new JArray(0.5, 0));
        Put("hero-walk.brlsanim", said.ToString());
        Put("hero.aseprite", Aseprite(2, 1, [50], [[Layer("body", 0), Tags(("walk", 0, 0, 0)), Cel(0, 0, 0, 1, 1, Blue)]]));
        Import("hero.aseprite");
        Assert.Equal((picture, clip, "linear"), (Guid("hero.png"), Guid("hero-walk.brlsanim"), _assets.GetSettings(picture).Value<string>("filter")));
        var again = Clip("hero-walk.brlsanim");
        Assert.Equal(20f, again.FrameRate);
        Assert.Equal((0, new AnimationEvent("step")), (Assert.Single(again.Events).Key, again.Events[0])); // the frame that landed is gone
        Assert.Equal((0.5f, 0f), again.Pivot);
    }

    [Fact]
    public void ATiledMap_BecomesAPrefab_WithWallsThingsAndMovingTiles()
    {
        Picture("tiles.png", 4, 2, Red, Green, Blue, None, Red, Red, Green, Green); // two tiles of 2 x 2: red green / red red, blue none / green green
        Picture("tree.png", 2, 4, [.. Enumerable.Repeat(Blue, 8)]);
        Put("Coin.brlsprefab", Encoding.UTF8.GetBytes(Coin()));
        Put("set.tsx", """
            <tileset name="ground" tilewidth="2" tileheight="2" tilecount="2" columns="2"><image source="tiles.png" width="4" height="2"/>
              <tile id="1" type="Wall"><animation><frame tileid="1" duration="200"/><frame tileid="0" duration="200"/></animation></tile></tileset>
            """);
        Put("level.tmx", """
            <!DOCTYPE map SYSTEM "http://mapeditor.org/dtd/1.0/map.dtd">
            <map orientation="orthogonal" width="3" height="2" tilewidth="2" tileheight="2">
              <properties><property name="music" value="forest"/></properties>
              <tileset firstgid="1" source="set.tsx"/>
              <tileset firstgid="10" name="trees" tilewidth="2" tileheight="4" tilecount="1" columns="0"><tile id="0"><image source="tree.png" width="2" height="4"/></tile></tileset>
              <layer name="ground" width="3" height="2" opacity="0.5"><data encoding="csv">1,2,0,
                2147483649,1,1</data></layer>
              <group name="above" offsetx="2"><layer name="trees" width="3" height="2"><data encoding="base64" compression="zlib">@@</data></layer></group>
              <objectgroup name="things">
                <object id="1" name="first coin" type="Coin" x="1" y="1"><point/></object>
                <object id="2" type="Door" x="2" y="0" width="4" height="2"><properties><property name="leadsTo" value="cave"/><property name="price" type="int" value="5"/></properties></object>
                <object id="3" name="Collision" type="Wall" x="0" y="2" width="2" height="2"/>
              </objectgroup>
            </map>
            """.Replace("@@", Packed(0, 0, 0, 0, 10, 0), StringComparison.Ordinal));
        var done = Import("level.tmx");
        Assert.Equal(["level-tiles.png", "level-pictures.png", "level.brlsprefab"], done.Files);

        var map = Load("level.brlsprefab");
        Assert.Equal((new Vector2(3, 2), "forest"), (map.GetComponent<MapObject>()!.Size, map.GetComponent<MapObject>()!.Text("music")));
        var ground = Find(map, "ground").GetComponent<Tilemap>()!;
        Assert.Equal([new(0, 0, 0) { Turn = TileTurn.FlipX }, new(1, 0, 0), new(2, 0, 0), new(0, 1, 0), new(1, 1, 1)], ground.Cells);
        Assert.Equal((0.5f, 2), (ground.Color.A, ground.Columns));
        var sheet = Image.Load(Full("level-tiles.png"));
        Assert.Equal((Red, Green), (Pixel(sheet, 0, 0), Pixel(sheet, 1, 0)));
        Assert.Equal(2, sheet.Height); // no pictures for turned ones
        Assert.Equal([0], ground.GetComponent<TilemapCollider2D>()!.IgnoredTiles.Order());
        var moving = Assert.Single(ground.Animations);
        Assert.Equal((1, 5f, 1, 0), (moving.Tile, moving.FramesPerSecond, ground.Shown(1, 0), ground.Shown(1, 0.25)));

        var tree = Find(map, "tile");
        Assert.Equal(new Vector2(1, 2), tree.GetComponent<SpriteRenderer>()!.Size);
        Assert.Equal((2.5f, 1f), (tree.Transform.Position.X, tree.Transform.Position.Y)); // stands on its cell, and its group is one cell to the right
        var coin = Find(map, "first coin");
        Assert.Equal((Guid("Coin.brlsprefab"), "Coin"), (coin.Prefab.Guid, coin.GetComponent<MapObject>()!.Type));
        Assert.NotNull(coin.GetComponent<CircleCollider2D>());
        Assert.Equal((0.5f, 1.5f), (coin.Transform.Position.X, coin.Transform.Position.Y));
        var door = Find(map, "Door");
        Assert.Equal((2f, 1.5f, "cave", 5f), (door.Transform.Position.X, door.Transform.Position.Y, door.GetComponent<MapObject>()!.Text("LeadsTo"), door.GetComponent<MapObject>()!.Number("price")));
        Assert.Equal(new Vector2(1, 1), Find(map, "Collision").GetComponent<BoxCollider2D>()!.Size);

        // the same map is the same file, and a changed picture or tileset is a reason to import it again
        var before = File.ReadAllText(Full("level.brlsprefab"));
        Import("level.tmx");
        Assert.Equal(before, File.ReadAllText(Full("level.brlsprefab")));
        Assert.Equal(["level.tmx"], ArtImporter.Affected(_assets, ["tiles.png"]));
        Assert.Equal(["level.tmx"], ArtImporter.Affected(_assets, ["set.tsx"]));
        Assert.Empty(ArtImporter.Affected(_assets, ["Coin.brlsprefab", "level-tiles.png"]));
    }

    [Fact]
    public void ShapesOfTiledsCollisionEditor_BecomeATileSet_ThatKeepsWhatIsAddedToIt()
    {
        Picture("tiles.png", 8, 2, [.. Enumerable.Repeat(Red, 16)]);
        const string Map = """
            <map orientation="orthogonal" width="4" height="1" tilewidth="2" tileheight="2">
              <tileset firstgid="1" name="ground" tilewidth="2" tileheight="2" tilecount="4" columns="4"><image source="tiles.png" width="8" height="2"/>
                <tile id="0"><objectgroup><object id="1" x="0" y="0" width="2" height="2"/></objectgroup></tile>
                <tile id="1"><objectgroup><object id="1" x="0" y="2"><polygon points="0,0 2,-2 2,0"/></object></objectgroup></tile>
                <tile id="2"><objectgroup><object id="1" x="0" y="0" width="0.5" height="0.5"/><object id="2" x="0" y="0.5" width="2" height="1.5"/></objectgroup></tile>
              </tileset>
              <layer name="ground" width="4" height="1"><data encoding="csv">1,2,3,4</data></layer>
            </map>
            """;
        Put("slopes.tmx", Map);
        var done = Import("slopes.tmx");
        Assert.Equal(["slopes-tiles.png", "slopes-tiles.brlstiles", "slopes.brlsprefab"], done.Files);
        Assert.Empty(done.Notes);

        TileSet Set() => TileSet.Parse(File.ReadAllText(Full("slopes-tiles.brlstiles")), "slopes");
        Assert.Equal((TileShape.Full, TileShape.SlopeUp, TileShape.Polygon), (Set().Info(0).Shape, Set().Info(1).Shape, Set().Info(2).Shape));
        Assert.Contains(new Vector2(1f, 0.75f), Set().Info(2).Points); // the largest first
        Assert.Contains(new Vector2(0.25f, 0.75f), Assert.Single(Set().Info(2).More));
        var ground = Find(Load("slopes.brlsprefab"), "ground");
        Assert.Equal(Guid("slopes-tiles.brlstiles"), ground.GetComponent<Tilemap>()!.TileSet.Guid);
        Assert.Equal([3], ground.GetComponent<TilemapCollider2D>()!.IgnoredTiles); // the one Tiled says nothing about

        var edited = Set();
        edited.Set(new TileInfo { Tile = 1, Shape = TileShape.SlopeUp, Tags = ["grass"] });
        edited.Set(new TileInfo { Tile = 3, Shape = TileShape.Bottom });
        Put("slopes-tiles.brlstiles", edited.Serialize());
        Put("slopes.tmx", Map.Replace("0,0 2,-2 2,0", "0,0 2,0 0,-2", StringComparison.Ordinal));
        Import("slopes.tmx");
        Assert.Equal((TileShape.SlopeDown, true, TileShape.Bottom), (Set().Info(1).Shape, Set().HasTag(1, "grass"), Set().Info(3).Shape));
        Assert.Empty(Find(Load("slopes.brlsprefab"), "ground").GetComponent<TilemapCollider2D>()!.IgnoredTiles);
    }

    [Fact]
    public void AnLdtkWorld_BecomesAPrefabForEachLevel()
    {
        Picture("tiles.png", 4, 2, Red, Green, Blue, None, Red, Red, Green, Green);
        Put("world.ldtk", """
            { "jsonVersion": "1.5.3", "defs": {
                "tilesets": [{ "uid": 1, "identifier": "Tiles", "relPath": "tiles.png", "tileGridSize": 2, "spacing": 0, "padding": 0, "__cWid": 2, "__cHei": 1, "enumTags": [] }],
                "layers": [{ "uid": 7, "intGridValues": [{ "value": 1, "identifier": "walls" }, { "value": 2, "identifier": "water" }] }] },
              "levels": [
                { "identifier": "Start", "worldX": 0, "worldY": 8, "pxWid": 4, "pxHei": 4, "fieldInstances": [{ "__identifier": "dark", "__value": true }], "layerInstances": [
                  { "__identifier": "Entities", "__type": "Entities", "__gridSize": 2, "__opacity": 1, "visible": true, "entityInstances": [
                    { "__identifier": "Player", "iid": "a", "px": [2, 4], "__pivot": [0.5, 1], "width": 2, "height": 2, "fieldInstances": [{ "__identifier": "lives", "__value": 3 }, { "__identifier": "name", "__value": null }] }] },
                  { "__identifier": "Ground", "__type": "IntGrid", "layerDefUid": 7, "__gridSize": 2, "__cWid": 2, "__cHei": 2, "__opacity": 1, "visible": true, "__tilesetDefUid": 1, "intGridCsv": [0, 2, 1, 1],
                    "autoLayerTiles": [{ "px": [0, 2], "src": [0, 0], "f": 0 }, { "px": [0, 2], "src": [2, 0], "f": 0 }, { "px": [2, 2], "src": [0, 0], "f": 2 }] }] },
                { "identifier": "Cave", "worldX": 4, "worldY": 8, "pxWid": 4, "pxHei": 4, "fieldInstances": [], "layerInstances": [] }] }
            """);
        var done = Import("world.ldtk");
        Assert.Equal(["world-Start-tiles.png", "world-Start.brlsprefab", "world-Cave.brlsprefab"], done.Files);
        var level = Load("world-Start.brlsprefab");
        Assert.True(level.GetComponent<MapObject>()!.Is("dark"));
        Assert.Equal([new(0, 0, 0), new(1, 0, 0) { Turn = TileTurn.FlipY }], Find(level, "Ground").GetComponent<Tilemap>()!.Cells);
        Assert.Equal([new(0, 0, 1)], Find(level, "Ground 2").GetComponent<Tilemap>()!.Cells); // two tiles in one cell
        var walls = Find(level, "walls");
        Assert.Equal([new(0, 0, 1), new(1, 0, 1)], walls.GetComponent<Tilemap>()!.Cells);
        Assert.NotNull(walls.GetComponent<TilemapCollider2D>());
        Assert.Null(Find(level, "water").GetComponent<TilemapCollider2D>());
        Assert.Null(Find(level, "Ground").GetComponent<TilemapCollider2D>());
        var player = Find(level, "Player");
        Assert.Equal((1f, 0.5f, 3f, null), (player.Transform.Position.X, player.Transform.Position.Y, player.GetComponent<MapObject>()!.Number("lives"), player.GetComponent<MapObject>()!.Text("name")));
    }

    [Theory]
    [InlineData("a.tmx", "<map orientation=\"isometric\"/>", "square cells")]
    [InlineData("a.tmx", "<map", "cannot be read")]
    [InlineData("a.tmx", "<map width=\"1\" height=\"1\" tilewidth=\"1\" tileheight=\"1\"><tileset firstgid=\"1\" source=\"gone.tsx\"/></map>", "is not there")]
    [InlineData("a.ldtk", "{}", "not an LDtk world")]
    [InlineData("a.ldtk", "{", "cannot be read")]
    [InlineData("a.aseprite", "not a picture", "not an Aseprite file")]
    public void WhatCannotBeImported_SaysWhy_AndWritesNothing(string file, string text, string why)
    {
        Put(file, text);
        Assert.Contains(why, Assert.Throws<ArtImportException>(() => Import(file)).Message, StringComparison.Ordinal);
        Assert.Equal([file, file + ".meta"], Directory.GetFiles(Path.Combine(_root, "Assets")).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ACutAsepriteFile_IsRefused_WhereverItEnds()
    {
        var whole = Aseprite(2, 2, [100], [[Layer("body", 0), Cel(0, 0, 0, 2, 2, Red, Red, Red, Red)]]);
        for (var length = 0; length < whole.Length; length += 3)
        {
            Assert.Throws<ArtImportException>(() => AsepriteFile.Read(whole[..length]));
        }
    }

    private ArtImportResult Import(string file) => ArtImporter.Import(_assets, EngineModuleSet.CreateRegistry(), file);

    private string Full(string path) => Path.Combine(_root, "Assets", path);

    private Guid Guid(string path) => _assets.TryGetGuid(path, out var guid) ? guid : throw new KeyNotFoundException(path);

    private void Put(string path, string text) => Put(path, Encoding.UTF8.GetBytes(text));

    private void Put(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets"));
        File.WriteAllBytes(Full(path), data);
        _assets.Refresh();
    }

    private void Picture(string path, int width, int height, params Color32[] pixels) =>
        Put(path, PngFile.Encode(new Image(width, height, [.. pixels.SelectMany(p => new[] { p.R, p.G, p.B, p.A })])));

    private SpriteAnimationClip Clip(string path) => SpriteAnimationClip.Parse(File.ReadAllText(Full(path)), path);

    private GameObject Load(string path) => new SceneSerializer(EngineModuleSet.CreateRegistry()).InstantiatePrefab(File.ReadAllText(Full(path)), new Scene("test"), sourceName: path).Root;

    private static GameObject Find(GameObject root, string name) => Under(root).First(o => o.Name == name);

    private static IEnumerable<GameObject> Under(GameObject root) => root.Transform.Children.SelectMany(c => Under(c.GameObject).Prepend(c.GameObject));

    private static string Coin()
    {
        var coin = new Scene("coin").CreateGameObject("Coin");
        coin.AddComponent<CircleCollider2D>();
        return new SceneSerializer(EngineModuleSet.CreateRegistry()).SerializePrefab(coin);
    }

    private static Color32 At(Image sheet, SpriteAnimationClip clip, int frame, int x)
    {
        var at = clip.FrameRect(clip.Frames.ToList().IndexOf(frame));
        return Pixel(sheet, (int)at.X + x, (int)at.Y);
    }

    private static Color32 Pixel(Image image, int x, int y)
    {
        var at = ((y * image.Width) + x) * 4;
        return new Color32(image.Pixels[at], image.Pixels[at + 1], image.Pixels[at + 2], image.Pixels[at + 3]);
    }

    private static string Packed(params int[] gids)
    {
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionMode.Compress, leaveOpen: true))
        {
            zlib.Write(gids.SelectMany(BitConverter.GetBytes).ToArray());
        }

        return Convert.ToBase64String(packed.ToArray());
    }

    // An .aseprite file as the program writes it: https://github.com/aseprite/aseprite/blob/main/docs/ase-file-specs.md
    private static byte[] Aseprite(int width, int height, int[] durations, byte[][][] frames)
    {
        var body = frames.SelectMany((chunks, i) => Bytes(w =>
        {
            w.Write(16 + chunks.Sum(c => c.Length));
            w.Write((ushort)0xF1FA);
            w.Write((ushort)chunks.Length);
            w.Write((ushort)durations[i]);
            w.Write(new byte[2]);
            w.Write(chunks.Length);
            w.Write(chunks.SelectMany(c => c).ToArray());
        })).ToArray();
        return Bytes(w =>
        {
            w.Write(128 + body.Length);
            w.Write((ushort)0xA5E0);
            w.Write((ushort)frames.Length);
            w.Write((ushort)width);
            w.Write((ushort)height);
            w.Write((ushort)32);
            w.Write(1);
            w.Write(new byte[128 - 18]);
            w.Write(body);
        });
    }

    private static byte[] Chunk(int type, Action<BinaryWriter> write)
    {
        var data = Bytes(write);
        return Bytes(w =>
        {
            w.Write(data.Length + 6);
            w.Write((ushort)type);
            w.Write(data);
        });
    }

    private static void Text(BinaryWriter w, string text)
    {
        w.Write((ushort)Encoding.UTF8.GetByteCount(text));
        w.Write(Encoding.UTF8.GetBytes(text));
    }

    private static byte[] Layer(string name, int level, int kind = 0, bool visible = true) => Chunk(0x2004, w =>
    {
        w.Write((ushort)(visible ? 1 : 0));
        w.Write((ushort)kind);
        w.Write((ushort)level);
        w.Write(new byte[6]);
        w.Write((byte)255);
        w.Write(new byte[3]);
        Text(w, name);
    });

    private static byte[] Cel(int layer, int x, int y, int width, int height, params Color32[] pixels) => Chunk(0x2005, w =>
    {
        Head(w, layer, x, y, 2);
        w.Write((ushort)width);
        w.Write((ushort)height);
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionMode.Compress, leaveOpen: true))
        {
            zlib.Write(pixels.SelectMany(p => new[] { p.R, p.G, p.B, p.A }).ToArray());
        }

        w.Write(packed.ToArray());
    });

    private static byte[] Linked(int layer, int frame) => Chunk(0x2005, w =>
    {
        Head(w, layer, 0, 0, 1);
        w.Write((ushort)frame);
    });

    private static void Head(BinaryWriter w, int layer, int x, int y, int kind)
    {
        w.Write((ushort)layer);
        w.Write((short)x);
        w.Write((short)y);
        w.Write((byte)255);
        w.Write((ushort)kind);
        w.Write(new byte[7]);
    }

    private static byte[] Tags(params (string Name, int From, int To, int Direction)[] tags) => Chunk(0x2018, w =>
    {
        w.Write((ushort)tags.Length);
        w.Write(new byte[8]);
        foreach (var (name, from, to, direction) in tags)
        {
            w.Write((ushort)from);
            w.Write((ushort)to);
            w.Write((byte)direction);
            w.Write(new byte[12]);
            Text(w, name);
        }
    });

    private static byte[] Bytes(Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream))
        {
            write(writer);
        }

        return stream.ToArray();
    }
}
