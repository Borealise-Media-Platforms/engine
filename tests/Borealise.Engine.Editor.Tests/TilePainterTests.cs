// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Tests;

public class TilePainterTests
{
    private static int Paint(TilePainter brush, Tilemap map, TileTool tool, (int X, int Y) from, (int X, int Y) to, bool erase = false) => brush.Paint(map, brush.Plan(map, tool, from, from, to, erase));

    private static Tilemap Map(int columns = 8)
    {
        var map = new Scene().CreateGameObject("Map").AddComponent<Tilemap>();
        map.Columns = columns;
        return map;
    }

    [Fact]
    public void ABrushOrALine_PaintsEveryCellOnItsWay_AndErases()
    {
        var (map, brush) = (Map(), new TilePainter { Tile = 3 });
        Assert.Equal(6, Paint(brush, map, TileTool.Brush, (0, 0), (5, 0)));
        Assert.Equal([0, 1, 2, 3, 4, 5], map.Cells.Select(c => c.X));
        Assert.Equal(0, Paint(brush, map, TileTool.Brush, (2, 0), (2, 0))); // same cell, same tile

        brush.Tile = 7;
        Assert.Equal(4, Paint(brush, map, TileTool.Line, (0, 0), (0, 3)));
        Assert.Equal(7, map.GetTile(0, 0));
        Assert.Equal([new(1, 1), new(2, 2), new(3, 3)], brush.Plan(map, TileTool.Line, (1, 1), (9, 9), (3, 3), false).Select(c => new Vector2(c.X, c.Y)));

        Assert.Equal(2, Paint(brush, map, TileTool.Brush, (4, 0), (5, 0), erase: true));
        Assert.Equal((-1, 7), (map.GetTile(5, 0), map.Count));
        brush.Tile = -1;
        Assert.Equal(1, Paint(brush, map, TileTool.Brush, (0, 0), (0, 0)));
    }

    [Fact]
    public void AStampOfSeveralTiles_RepeatsItself_WhereverItIsPainted()
    {
        // 2 x 2 of the sheet, the top row first
        var (map, brush) = (Map(), new TilePainter { Stamp = TileStamp.FromSheet(9, 18, 8) });
        Assert.Equal(-2, brush.Tile);
        Assert.Equal(9, Paint(brush, map, TileTool.Rectangle, (0, 0), (2, 2)));
        Assert.Equal([9, 10, 9, 17, 18, 17, 9, 10, 9], Rows(map, 0, 2));

        map.Clear();
        brush.Paint(map, brush.Plan(map, TileTool.Brush, (0, 0), (0, 0), (0, 0), false));
        brush.Paint(map, brush.Plan(map, TileTool.Brush, (0, 0), (0, 0), (1, 0), false)); // dragged on: the pattern stays where it began
        Assert.Equal([9, 10, 9], Enumerable.Range(0, 3).Select(x => map.GetTile(x, 1)));
        Assert.Equal([17, 18, 17], Enumerable.Range(0, 3).Select(x => map.GetTile(x, 0)));

        brush.Turn(map, TileTurn.Clockwise);
        Assert.Equal((17, 9, 18, 10), (brush.Stamp.At(0, 1)!.Value.Tile, brush.Stamp.At(1, 1)!.Value.Tile, brush.Stamp.At(0, 0)!.Value.Tile, brush.Stamp.At(1, 0)!.Value.Tile));
        Assert.All(brush.Stamp.Cells, c => Assert.Equal(TileTurn.Clockwise, c.Turn));
        Assert.Equal((3, 1), (TileStamp.FromSheet(0, 16, 8).Turned(TileTurn.CounterClockwise).Width, TileStamp.FromSheet(0, 16, 8).Turned(TileTurn.CounterClockwise).Height));
    }

    [Fact]
    public void AFill_TakesWhatLooksAlike_AndNeverAPlaceWithoutAnEnd()
    {
        var (map, brush) = (Map(), new TilePainter { Tile = 1 });
        Assert.False(TilePainter.IsClosed(map, (0, 0)));
        Paint(brush, map, TileTool.Rectangle, (0, 0), (4, 4));
        Paint(brush, map, TileTool.Rectangle, (1, 1), (3, 3), erase: true);
        brush.Tile = 2;
        Assert.Equal(9, Paint(brush, map, TileTool.Fill, (2, 2), (2, 2)));
        Assert.Equal(16, Paint(brush, map, TileTool.Fill, (0, 0), (0, 0)));
        Assert.False(TilePainter.IsClosed(map, (9, 9)));
        Assert.Equal(0, Paint(brush, map, TileTool.Fill, (9, 9), (9, 9)));
    }

    [Fact]
    public void APieceOfTheMap_IsMovedCopiedTurnedAndDeleted()
    {
        var (map, brush) = (Map(), new TilePainter { Tool = TileTool.Select });
        map.Cells = [new(0, 0, 1), new(1, 0, 2), new(5, 0, 9), new(6, 1, 8)];
        Assert.Equal(0, brush.Delete(map));
        brush.Select(map, TileArea.Between((1, 1), (0, 0)));
        Assert.Null(brush.SelectionOn(Map()));

        Assert.True(brush.Move(map, 5, 0) > 0);
        Assert.Equal([new(5, 0, 1), new(6, 0, 2), new(6, 1, 8)], map.Cells); // empty cells of the piece cover nothing
        Assert.Equal(new TileArea(5, 0, 2, 2), brush.SelectionOn(map));

        Assert.True(brush.Copy(map));
        brush.Turn(map, TileTurn.FlipX);
        Assert.Equal([new(5, 0, 2) { Turn = TileTurn.FlipX }, new(6, 0, 1) { Turn = TileTurn.FlipX }, new(5, 1, 8) { Turn = TileTurn.FlipX }], map.Cells);
        Assert.Equal(3, brush.Delete(map));
        Assert.True(brush.Paste());
        Assert.Equal((TileTool.Brush, 3), (brush.Tool, Paint(brush, map, brush.Tool, (0, 0), (0, 0))));
        Assert.Equal([new(0, 0, 1), new(1, 0, 2), new(1, 1, 8)], map.Cells);
        Assert.True(brush.Pick(map, new TileArea(1, 1, 1, 1)));
        Assert.Equal(8, brush.Tile);
        Assert.False(brush.Pick(map, new TileArea(9, 9, 1, 1)));
    }

    [Fact]
    public void AutoTiles_FitTheirEdgesAndCorners_WhereverTheyArePainted()
    {
        // a sheet 8 wide: the 3 x 3 block at 8, corners inwards at 11, a flower at 5
        var map = new Scene("t").CreateGameObject("map").AddComponent<Tilemap>();
        map.Columns = 8;
        map.AutoTiles = [new AutoTile { Name = "Grass", First = 8, InsideCorners = 11 }];
        var brush = new TilePainter { Auto = 0 };
        int Paint(Vector2 from, Vector2 to, bool erase = false) => TilePainterTests.Paint(brush, map, TileTool.Rectangle, map.WorldToCell(from), map.WorldToCell(to), erase);

        Assert.True(Paint(new Vector2(0.5f, 0.5f), new Vector2(2.5f, 2.5f)) > 0);
        Assert.Equal([8, 9, 10, 16, 17, 18, 24, 25, 26], Rows(map, 0, 2));

        Paint(new Vector2(0.5f, 3.5f), new Vector2(0.5f, 3.5f)); // a cell on top of the left corner: two corners at once turn inwards or go straight
        Assert.Equal((16, 9), (map.GetTile(0, 2), map.GetTile(1, 2)));
        Paint(new Vector2(3.5f, 0.5f), new Vector2(4.5f, 4.5f));
        Paint(new Vector2(0.5f, 3.5f), new Vector2(4.5f, 4.5f));
        Assert.Equal(17, map.GetTile(1, 2));
        Paint(new Vector2(2.5f, 2.5f), new Vector2(2.5f, 2.5f), erase: true); // a hole: the corners around it look inwards
        Assert.Equal([11, 25, 12, 18, -1, 16, 19, 9, 20], Rows(map, 1, 3));

        Assert.True(map.PaintAuto(2, 2, "Grass"));
        Assert.False(map.PaintAuto(2, 2, "Grass"));
        Assert.Equal(17, map.GetTile(2, 2));
        Assert.True(map.PaintAuto(2, 2, "Grass", there: false));
        Assert.Equal(-1, map.GetTile(2, 2));
        Assert.Throws<ArgumentException>(() => map.PaintAuto(0, 0, "Snow"));
    }

    [Fact]
    public void AutoTiles_HavePiecesOneTileWide_AndFlowersThatStayWhereTheyAre()
    {
        var map = new Scene("t").CreateGameObject("map").AddComponent<Tilemap>();
        map.Columns = 6;
        map.AutoTiles = [new AutoTile { Name = "Wall", Size = 4 }];
        map.PaintAuto(5, 5, "Wall");
        Assert.Equal(21, map.GetTile(5, 5)); // alone: the corner of the fourth row and column
        map.PaintAuto(6, 5, "Wall");
        map.PaintAuto(7, 5, "Wall");
        Assert.Equal((18, 19, 20), (map.GetTile(5, 5), map.GetTile(6, 5), map.GetTile(7, 5)));

        var lawn = new AutoTile { Name = "Lawn", Middles = [4, 5], Sprinkle = 0.25f };
        var middles = Enumerable.Range(0, 4000).Select(i => lawn.Fit(i % 80, i / 80, 6, (_, _) => true)).ToList();
        Assert.InRange(middles.Count(m => m is 4 or 5) / 4000f, 0.2f, 0.3f);
        Assert.Equal(middles, Enumerable.Range(0, 4000).Select(i => lawn.Fit(i % 80, i / 80, 6, (_, _) => true)));
        Assert.True(lawn.Has(5, 6) && !lawn.Has(3, 6));
    }

    [Fact]
    public void AutoAndMovingTiles_AreSavedWithTheMap()
    {
        var registry = new ComponentRegistry().Register<Transform>().Register<Tilemap>();
        var map = new Scene("t").CreateGameObject("map").AddComponent<Tilemap>();
        map.AutoTiles = [new AutoTile { Name = "Grass", First = 3, Size = 4, InsideCorners = 9, Middles = [7], Sprinkle = 0.5f }];
        map.Animations = [new TileAnimation { Tile = 2, Frames = [2, 3], FramesPerSecond = 4f }];
        var again = new SceneSerializer(registry).InstantiatePrefab(new SceneSerializer(registry).SerializePrefab(map.GameObject), new Scene("again")).Root.GetComponent<Tilemap>()!;
        var auto = Assert.Single(again.AutoTiles);
        Assert.Equal(("Grass", 3, 4, 9, 0.5f), (auto.Name, auto.First, auto.Size, auto.InsideCorners, auto.Sprinkle));
        Assert.Equal([7], auto.Middles);
        Assert.Equal((2, 3, 2), (again.Shown(2, 0.1), again.Shown(2, 0.3), again.Shown(2, 0.6)));
        Assert.Equal(1, again.Shown(1, 0.3));
    }

    /// <summary>The tiles of a square, the top row first.</summary>
    private static List<int> Rows(Tilemap map, int from, int to) => [.. Enumerable.Range(from, to - from + 1).Reverse().SelectMany(y => Enumerable.Range(from, to - from + 1).Select(x => map.GetTile(x, y)))];
}
