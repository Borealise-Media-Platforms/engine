// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Scenes.Tests;

public class TilemapTests
{
    [Fact]
    public void Tiles_AreSparse_AndChangesAreReported()
    {
        var map = new Scene().CreateGameObject("Map").AddComponent<Tilemap>();
        var changes = 0;
        map.Changed += _ => changes++;

        Assert.True(map.SetTile(2, -1, 5));
        Assert.False(map.SetTile(2, -1, 5)); // same tile: no change
        Assert.Equal(5, map.GetTile(2, -1));
        Assert.Equal(-1, map.GetTile(0, 0));
        Assert.True(map.SetTile(2, -1, -1));
        Assert.Equal(0, map.Count);
        Assert.False(map.SetTile(9, 9, -1));
        Assert.Equal(2, changes);
    }

    [Fact]
    public void CellsMapToWorldThroughTheTransform_AndSheetRectsUseTheGrid()
    {
        var go = new Scene().CreateGameObject("Map");
        go.Transform.Position = new Vector2(10, 5);
        var map = go.AddComponent<Tilemap>();
        (map.CellSize, map.Columns, map.TileWidth, map.TileHeight) = (new Vector2(2, 1), 4, 16, 8);

        Assert.Equal(new Vector2(16, 4), map.CellToWorld(3, -1));
        Assert.Equal((3, -1), map.WorldToCell(new Vector2(17.9f, 4.5f)));
        Assert.Equal((-1, 0), map.WorldToCell(new Vector2(9.5f, 5.2f)));
        Assert.Equal(new Rect(16, 8, 16, 8), map.SourceRect(5));
    }

    [Fact]
    public void SheetRects_SkipTheMarginAndTheSpacing()
    {
        var map = new Scene().CreateGameObject("Map").AddComponent<Tilemap>();
        (map.Columns, map.TileWidth, map.TileHeight, map.Margin, map.Spacing) = (27, 16, 16, 0, 1); // Kenney's 457 x 305 sheets

        Assert.Equal(new Rect(0, 0, 16, 16), map.SourceRect(0));
        Assert.Equal(new Rect(17, 17, 16, 16), map.SourceRect(28));
        Assert.Equal(18, map.RowsIn(305));
        map.Margin = 2;
        Assert.Equal(new Rect(19, 2, 16, 16), map.SourceRect(1));
        map.Spacing = -3;
        Assert.Equal(0, map.Spacing);
    }

    [Fact]
    public void Cells_SurviveSerialization_InStableOrder()
    {
        var scene = new Scene();
        var map = scene.CreateGameObject("Map").AddComponent<Tilemap>();
        map.SetTile(1, 1, 3);
        map.SetTile(-2, 0, 7);
        map.SetTile(0, 0, 1);
        (map.SortingOrder, map.Margin, map.Spacing) = (-3, 1, 2);
        var serializer = new SceneSerializer(TestRegistry.Create());

        var json = serializer.Serialize(scene);
        var copy = serializer.Deserialize(json).Scene.Find("Map")!.GetComponent<Tilemap>()!;
        Assert.Equal([new TileCell(-2, 0, 7), new TileCell(0, 0, 1), new TileCell(1, 1, 3)], copy.Cells);
        Assert.Equal((-3, 1, 2), (copy.SortingOrder, copy.Margin, copy.Spacing));
        Assert.Equal(json, serializer.Serialize(serializer.Deserialize(json).Scene));
    }

    public static TheoryData<TileTurn> Turns => [.. Enumerable.Range(0, 8).Select(t => (TileTurn)t)];

    [Theory]
    [MemberData(nameof(Turns))]
    public void ATurn_IsDrawnAsItIsMeant_AndMixesWithOthers(TileTurn turn)
    {
        var at = new Vector2(0.25f, 0.125f);
        var (flipX, flipY, quarter) = turn.Look();
        var flipped = new Vector2(flipX ? 1f - at.X : at.X, flipY ? 1f - at.Y : at.Y);
        Assert.Equal(turn.Apply(at), quarter ? new Vector2(1f - flipped.Y, flipped.X) : flipped);
        foreach (var next in Enumerable.Range(0, 8).Select(t => (TileTurn)t))
        {
            Assert.Equal(next.Apply(turn.Apply(at)), turn.Then(next).Apply(at));
        }

        Assert.Equal(turn, turn.Then(TileTurn.Clockwise).Then(TileTurn.CounterClockwise));
        Assert.Equal(new Vector2(0f, 1f), TileTurn.Clockwise.Apply(Vector2.Zero)); // the bottom left goes to the top
    }

    [Fact]
    public void TurnedCells_ComeBackFromTheFile_WhereOthersSayNothingOfIt()
    {
        var go = new Scene().CreateGameObject("Map");
        var map = go.AddComponent<Tilemap>();
        map.SetTile(0, 0, 3);
        Assert.True(map.SetTile(1, 0, 3, TileTurn.Clockwise));
        Assert.True(map.SetTile(1, 0, 3, TileTurn.FlipY));
        Assert.False(map.SetTile(1, 0, 3, TileTurn.FlipY));
        var serializer = new SceneSerializer(World2DComponents.Register(ComponentRegistry.CreateDefault()));
        var json = serializer.Serialize(go.Scene);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(json, "\"turn\""));
        var copy = serializer.Deserialize(json).Scene.Find("Map")!.GetComponent<Tilemap>()!;
        Assert.Equal(map.Cells, copy.Cells);
        Assert.Equal(new TileCell(1, 0, 3) { Turn = TileTurn.FlipY }, copy.CellAt(new Vector2(1.5f, 0.5f)));
        var (x, y, tile) = copy.GetCell(0, 0);
        Assert.Equal((0, 0, 3), (x, y, tile));
    }

    private sealed class Files : ITextAssetReader
    {
        public string Text { get; set; } = "";

        public int Revision { get; set; }

        public string ReadText(AssetRef asset, string assetType) => Text;
    }

    [Fact]
    public void ATileSet_SaysWhatTheMapsWithItLookLike_AndIsReadAgainAfterAChange()
    {
        var set = new TileSet
        {
            Texture = new AssetRef(Guid.NewGuid()), TileWidth = 8, TileHeight = 8, Columns = 4, Spacing = 1,
            AutoTiles = [new AutoTile { Name = "Grass" }], Animations = [new TileAnimation { Tile = 1, Frames = [1, 2], FramesPerSecond = 1f }],
        };
        set.Set(new TileInfo { Tile = 2, Shape = TileShape.Polygon, Points = [new(0, 0), new(1, 0), new(0.5f, 1)], Tags = ["spikes"] });
        set.Set(new TileInfo { Tile = 3 }); // nothing to say about it
        var files = new Files { Text = set.Serialize() };
        var again = TileSet.Parse(files.Text, "set");
        Assert.Equal(files.Text, again.Serialize());
        Assert.Equal(TileShape.Polygon, Assert.Single(again.Tiles).Shape);

        var map = new Scene { TextAssets = files }.CreateGameObject("Map").AddComponent<Tilemap>();
        map.Columns = 9;
        Assert.Equal(9, map.Tiles.Columns);
        var changes = 0;
        map.Changed += _ => changes++;
        map.TileSet = new AssetRef(Guid.NewGuid());
        Assert.Equal((1, 4, 9f, 2), (changes, map.Tiles.Columns, map.SourceRect(5).Y, map.Shown(1, 1.5)));
        map.PaintAuto(0, 0, "Grass");
        map.SetTile(5, 5, 2);
        Assert.True(map.HasTag(new Vector2(5.5f, 5.5f), "spikes"));

        set.Columns = 6;
        files.Text = set.Serialize();
        Assert.Equal(4, map.Tiles.Columns);
        files.Revision++;
        Assert.Equal(6, map.Tiles.Columns);
        (files.Text, files.Revision) = ("{", 7);
        Assert.Equal(9, map.Tiles.Columns); // broken: its own settings
    }

    [Theory]
    [InlineData("{}", "schemaVersion")]
    [InlineData("{ \"schemaVersion\": 1, \"columns\": 0 }", "columns")]
    [InlineData("{ \"schemaVersion\": 1, \"colums\": 3 }", "colums")]
    [InlineData("{ \"schemaVersion\": 1, \"tiles\": [{ \"tile\": -1, \"tags\": [\"a\"] }] }", "sheet index")]
    [InlineData("{ \"schemaVersion\": 1, \"tiles\": [{ \"tile\": 1, \"shape\": \"polygon\" }] }", "3 points")]
    [InlineData("{ \"schemaVersion\": 1, \"tiles\": [{ \"tile\": 1, \"shape\": \"polygon\", \"points\": [{\"x\":0,\"y\":0},{\"x\":1,\"y\":1},{\"x\":1,\"y\":0},{\"x\":0,\"y\":0.9}] }] }", "cross")]
    public void ATileSetThatCannotWork_SaysWhy(string json, string why) =>
        Assert.Contains(why, Assert.Throws<Borealise.Engine.Serialization.SerializationException>(() => TileSet.Parse(json, "set")).Message, StringComparison.Ordinal);
}
