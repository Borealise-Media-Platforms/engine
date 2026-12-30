// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Tests;

public sealed class SpriteCutDocumentTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-cutting-").FullName;
    private readonly string _file;

    public SpriteCutDocumentTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets"));
        _file = Path.Combine(_root, "Assets", "hero.png");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>Boxes of paint on a clear picture.</summary>
    private static Image Paint(int width, int height, params Rect[] boxes)
    {
        var pixels = new byte[width * height * 4];
        foreach (var box in boxes)
        {
            for (var y = (int)box.Y; y < box.Y + box.Height; y++)
            {
                for (var x = (int)box.X; x < box.X + box.Width; x++)
                {
                    pixels[(((y * width) + x) * 4) + 3] = 255;
                }
            }
        }

        return new Image(width, height, pixels);
    }

    private (SpriteCutDocument Document, AssetDatabase Assets) Open(Image image)
    {
        Write(image);
        var assets = AssetDatabase.OpenForEditing(Path.Combine(_root, "Assets"), Path.Combine(_root, "Library"));
        return (new SpriteCutDocument(assets, assets.Assets.Single(a => a.Path == "hero.png").Guid), assets);
    }

    private void Write(Image image)
    {
        using var stream = File.Create(_file);
        new StbImageWriteSharp.ImageWriter().WritePng(image.Pixels, image.Width, image.Height, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, stream);
    }

    [Fact]
    public void Shapes_AreFoundByWhatIsSeen_AndNearPiecesAreOne()
    {
        Rect[] boxes = [new(2, 3, 10, 8), new(15, 2, 6, 6), new(4, 30, 5, 5)];
        var image = Paint(40, 40, [.. boxes, new(30, 30, 1, 1)]); // and a speck of dust
        Assert.Equal([boxes[0], boxes[1], boxes[2]], ShapeFinder.Find(image));

        Assert.Equal(3, ShapeFinder.Find(image, distance: 2).Count); // three empty pixels between the first two
        Assert.Equal([new Rect(2, 2, 19, 9), boxes[2]], ShapeFinder.Find(image, distance: 3));

        Assert.Equal(boxes[1], ShapeFinder.At(image, new Vector2(16, 4)));
        Assert.Null(ShapeFinder.At(image, new Vector2(25, 20)));
        Assert.Empty(ShapeFinder.Find(Paint(8, 8)));
    }

    [Fact]
    public void Shapes_ThatMeetOnlyFurtherDown_AreOne_AndWhatIsInsideOneBelongsToIt()
    {
        // A cup: two walls that a floor joins; something floats in it.
        var cup = Paint(30, 30, new Rect(2, 2, 3, 20), new Rect(20, 2, 3, 20), new Rect(2, 20, 21, 3), new Rect(10, 5, 5, 5));
        Assert.Equal([new Rect(2, 2, 21, 21)], ShapeFinder.Find(cup));
    }

    [Fact]
    public void Shapes_AreInTheOrderOneReadsThem() =>
        Assert.Equal([1f, 12f, 25f, 3f], ShapeFinder.InRows([new(25, 2, 9, 9), new(3, 20, 5, 5), new(12, 5, 5, 6), new(1, 0, 8, 12)]).Select(r => r.X));

    [Fact]
    public void CuttingAnew_KeepsWhatWasThere()
    {
        var (document, _) = Open(Paint(48, 16, new Rect(0, 0, 14, 14), new Rect(17, 1, 14, 14)));
        var grid = new SheetGrid(document.Texture, 16, 16, 3);
        document.Replace(document.Anew(document.Cells(grid), new Vector2(0.5f, 0f)));
        Assert.Equal([("hero_0", new Rect(0, 0, 16, 16)), ("hero_1", new Rect(16, 0, 16, 16))], document.Cuts.Select(c => (c.Name, c.Rect))); // the third cell is empty
        Assert.All(document.Cuts, c => Assert.Equal(new Vector2(0.5f, 0f), c.Pivot));

        document.Rename([1], "jump");
        document.Change([1], c => c with { Border = new Vector4(2, 2, 100, 2) });
        Assert.Equal(new Vector4(2, 2, 14, 2), document.Cuts[1].Border); // no wider than the cut
        var ids = document.Cuts.Select(c => c.Id).ToList();
        document.Replace(document.Anew(ShapeFinder.Find(document.Picture), new Vector2(0.5f, 0.5f)));
        Assert.Equal(ids, document.Cuts.Select(c => c.Id));
        Assert.Equal(("jump", new Rect(17, 1, 14, 14), 2f), (document.Cuts[1].Name, document.Cuts[1].Rect, document.Cuts[1].Border.X));
    }

    [Fact]
    public void Cuts_AreMovedNamedAndTakenOut_OneStepBackEach()
    {
        var (document, _) = Open(Paint(32, 32));
        Assert.Equal(0, document.Add(new Rect(1.4f, 2.6f, 8f, 8f)));
        document.Add(new Rect(28f, 28f, 20f, -10f)); // drawn upwards, and out of the picture
        document.Commit();
        Assert.Equal([new Rect(1, 3, 8, 8), new Rect(28, 18, 4, 10)], document.Cuts.Select(c => c.Rect));
        Assert.Equal(["hero_0", "hero_1"], document.Cuts.Select(c => c.Name));
        Assert.Equal((0, -1), (document.At(new Vector2(4, 4)), document.At(new Vector2(20, 4))));

        document.Move([0, 1], new Vector2(-5f, 30f)); // together, as far as there is room for both
        document.Commit();
        Assert.Equal([new Rect(0, 7, 8, 8), new Rect(27, 22, 4, 10)], document.Cuts.Select(c => c.Rect));
        document.Rename([0, 1], "coin");
        document.Remove([0]);
        document.Commit();
        Assert.Equal("coin_1", Assert.Single(document.Cuts).Name);
        document.Undo();
        document.Undo();
        Assert.Equal(new Rect(1, 3, 8, 8), document.Cuts[0].Rect);
        document.Redo();
        Assert.Equal("hero_0", document.Cuts[0].Name);
    }

    [Fact]
    public void Saving_WritesTheMeta_AndLeavesTheOtherSettings()
    {
        var (document, assets) = Open(Paint(32, 32));
        document.Add(new Rect(0, 0, 8, 8));
        Assert.Empty(assets.UpdateSettings(document.Texture, JObject.Parse("""{ "filter": "point", "pixelsPerUnit": 16 }"""))); // in Properties, meanwhile
        document.Commit();
        Assert.Equal(OutsideChange.None, document.CheckDisk());
        Assert.True(document.IsDirty);
        Assert.Contains("hero_0", document.Committed, StringComparison.Ordinal);
        Assert.Empty(document.Save());

        Assert.False(document.IsDirty);
        var settings = assets.GetTextureSettings(document.Texture);
        Assert.Equal((TextureFilter.Point, 16f, "hero_0"), (settings.Filter, settings.PixelsPerUnit, settings.Sprites.Single().Name));
        Assert.Equal(OutsideChange.None, document.CheckDisk());

        File.WriteAllText(document.MetaPath, File.ReadAllText(document.MetaPath).Replace("hero_0", "coin", StringComparison.Ordinal)); // git
        Assert.Equal(OutsideChange.Reloaded, document.CheckDisk());
        Assert.Equal("coin", document.Cuts[0].Name);
    }

    [Fact]
    public void AReplacedPicture_ShowsWhatIsOutside_AndTakesTheCutsWithIt()
    {
        var (document, assets) = Open(Paint(32, 32));
        document.Add(new Rect(16, 16, 16, 16));
        document.Change([0], c => c with { Border = new Vector4(4, 4, 4, 4) });
        document.Save();
        Write(Paint(16, 16));
        assets.Refresh();

        document = new SpriteCutDocument(assets, document.Texture);
        Assert.True(document.IsOtherSize);
        Assert.True(document.IsOutside(document.Cuts[0]));
        document.ScaleWithPicture();
        Assert.False(document.IsOtherSize || document.IsOutside(document.Cuts[0]));
        Assert.Equal((new Rect(8, 8, 8, 8), new Vector4(2, 2, 2, 2)), (document.Cuts[0].Rect, document.Cuts[0].Border));
    }

    [Fact]
    public void Uses_SaysWhichFilesShowACut()
    {
        var (document, assets) = Open(Paint(32, 32));
        document.Add(new Rect(0, 0, 8, 8));
        document.Add(new Rect(8, 0, 8, 8));
        document.Save();
        var used = new AssetRef(document.Texture, document.Cuts[1].SubAsset);
        File.WriteAllText(Path.Combine(_root, "Assets", "a.brls"), $$"""{ "schemaVersion": 1, "gameObjects": [{ "id": "{{Guid.NewGuid()}}", "name": "A", "components": [{ "type": "x", "data": { "texture": "{{used}}" } }] }] }""");
        assets.Refresh();

        Assert.Empty(document.Uses([document.Cuts[0]]));
        var use = Assert.Single(document.Uses(document.Cuts));
        Assert.Equal(("a.brls", "hero_1"), (use.File, Assert.Single(use.Cuts)));
        Assert.Empty(document.Uses(document.Cuts, [("a.brls", "{}")])); // taken off in the open scene, which is not saved yet
    }
}
