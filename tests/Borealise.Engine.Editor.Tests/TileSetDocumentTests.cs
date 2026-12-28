// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Editor.Tests;

public sealed class TileSetDocumentTests : IDisposable
{
    private readonly string _file = Path.Combine(Directory.CreateTempSubdirectory("brls-tiles-").FullName, "Forest.brlstiles");

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_file)!, recursive: true);

    [Fact]
    public void ShapesAndTags_AreGivenToManyTiles_AndEachEditIsOneStepBack()
    {
        TileSetDocument.CreateNew(_file);
        var document = new TileSetDocument(_file);
        document.SetTag([1, 2, 3], "ice", on: true);
        document.Commit();
        document.SetShape([1, 2], TileShape.SlopeUp);
        document.Commit();
        document.SetTag([2], "ICE", on: false);
        document.Commit();
        Assert.Equal((TileShape.SlopeUp, true, false), (document.Set.Info(2).Shape, document.Set.HasTag(1, "ice"), document.Set.HasTag(2, "ice")));
        Assert.Equal(["ice"], document.Tags);
        Assert.True(document.IsDirty);
        document.Save();
        Assert.False(document.IsDirty);
        Assert.Equal(TileShape.SlopeUp, new TileSetDocument(_file).Set.Info(1).Shape);

        document.Undo();
        Assert.True(document.Set.HasTag(2, "ice"));
        document.Undo();
        document.Undo();
        document.Undo(); // nothing left
        Assert.Empty(document.Set.Tiles);
        document.Redo();
        Assert.Equal(3, document.Set.Tiles.Count);
    }

    [Fact]
    public void CornersOfAShape_AreMovedAddedAndTakenOut_WhileItStillWorks()
    {
        TileSetDocument.CreateNew(_file);
        var document = new TileSetDocument(_file);
        Assert.True(document.SetCorner(4, 2, new Vector2(0.52f, 0.7f))); // from the full square
        Assert.Equal(TileShape.Polygon, document.Set.Info(4).Shape);
        Assert.Contains(new Vector2(0.5f, 0.6875f), document.Set.Info(4).Points);
        Assert.True(document.SetCorner(4, 1, new Vector2(0.5f, 0f), insert: true));
        Assert.Equal(5, document.Set.Info(4).Points.Length);
        Assert.False(document.SetCorner(4, 1, new Vector2(0f, 2f))); // on another corner
        Assert.True(document.SetCorner(4, 1, null));
        Assert.True(document.SetCorner(4, 0, null));
        Assert.False(document.SetCorner(4, 0, null)); // two are no shape
        Assert.False(document.SetCorner(4, 9, Vector2.Zero));
    }

    [Fact]
    public void AMapsOwnSettings_BecomeATileSet()
    {
        var map = new Scene().CreateGameObject("Map").AddComponent<Tilemap>();
        (map.Texture, map.TileWidth, map.Columns) = (new AssetRef(Guid.NewGuid()), 18, 20);
        map.AutoTiles = [new AutoTile { Name = "Grass", First = 3 }];
        var set = TileSetDocument.From(map, [7]);
        Assert.Equal((map.Texture, 18, 20, "Grass"), (set.Texture, set.TileWidth, set.Columns, set.AutoTiles[0].Name));
        Assert.Equal((TileShape.None, TileShape.Full), (set.Info(7).Shape, set.Info(8).Shape));
        Assert.NotSame(map.AutoTiles, set.AutoTiles);
    }
}
