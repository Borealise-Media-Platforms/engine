// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Tests;

public class TilePainterTests
{
    [Fact]
    public void Stroke_PaintsEveryCellAlongAFastDrag_AndErases()
    {
        var map = new Scene().CreateGameObject("Map").AddComponent<Tilemap>();

        Assert.Equal(6, TilePainter.Stroke(map, new Vector2(0.5f, 0.5f), new Vector2(5.5f, 0.5f), 3));
        Assert.Equal([0, 1, 2, 3, 4, 5], map.Cells.Select(c => c.X));
        Assert.Equal(0, TilePainter.Stroke(map, new Vector2(2.2f, 0.7f), new Vector2(2.8f, 0.1f), 3)); // same cell, same tile

        Assert.Equal(4, TilePainter.Stroke(map, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 3.5f), 7)); // vertical
        Assert.Equal(7, map.GetTile(0, 0));

        Assert.Equal(2, TilePainter.Stroke(map, new Vector2(4.5f, 0.5f), new Vector2(5.5f, 0.5f), -1));
        Assert.Equal(-1, map.GetTile(5, 0));
        Assert.Equal(7, map.Count);
    }

    [Fact]
    public void AutoTiles_FitTheirEdgesAndCorners_WhereverTheyArePainted()
    {
        // a sheet 8 wide: the 3 x 3 block at 8, corners inwards at 11, a flower at 5
        var map = new Scene("t").CreateGameObject("map").AddComponent<Tilemap>();
        map.Columns = 8;
        map.AutoTiles = [new AutoTile { Name = "Grass", First = 8, InsideCorners = 11 }];
        var brush = new TilePainter { Auto = 0 };
        int Paint(Vector2 from, Vector2 to, bool erase = false) => brush.Fitted(map, TilePainter.Rectangle(map, from, to, brush.Paints(map, erase)));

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
