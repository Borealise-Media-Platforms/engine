// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Tests;

/// <summary>The tiles of the Project panel: their places, what is picked, and the small pictures on them.</summary>
public sealed class TileLayoutTests
{
    [Fact]
    public void EveryTile_IsFoundAtItsPlace_AndOnlyTheVisibleAreDrawn()
    {
        foreach (var layout in new[] { new TileLayout(1000, 500, 72), new TileLayout(1000, 500, TileLayout.Least), new TileLayout(1000, 30, 144) })
        {
            foreach (var i in new[] { 0, 1, 7, 999 })
            {
                var (x, y) = layout.At(i);
                Assert.Equal(i, layout.Hit(x + 1, y + 1));
                var (from, to) = layout.Shown(y, 1);
                Assert.InRange(i, from, to - 1);
            }

            var (first, end) = layout.Shown(0, 300);
            Assert.Equal(0, first);
            Assert.True(end < 100);
            Assert.Equal(-1, layout.Hit(5, layout.Height + 50));
            Assert.Equal((1000, 1000), layout.Shown(1e6, 300));
        }

        Assert.Equal(1, new TileLayout(10, 500, TileLayout.Least).Columns);
        Assert.Equal((0, 0), new TileLayout(0, 500, 72).Shown(0, 300));
    }

    [Fact]
    public void ArrowsGoAcrossAndDown_AndStayInside()
    {
        var layout = new TileLayout(7, 8 + (3 * 88), 72); // three in a row
        Assert.Equal(3, layout.Columns);
        Assert.Equal((0, 1, 4), (layout.Step(-1, 1, 0), layout.Step(0, 1, 0), layout.Step(1, 0, 1)));
        Assert.Equal((0, 6, 1), (layout.Step(0, -1, 0), layout.Step(5, 0, 1), layout.Step(1, 0, -1)));
        Assert.Equal((6, -1), (layout.Step(6, 0, 1), new TileLayout(0, 300, 72).Step(0, 1, 0)));
    }

    [Fact]
    public void CtrlAndShift_PickSeveral()
    {
        string[] order = ["a", "b", "c", "d", "e"];
        var picked = new PickedFiles();
        string Now() => string.Concat(order.Where(picked.Has));
        picked.Pick(order, "b", toggle: false, range: false);
        picked.Pick(order, "d", toggle: false, range: true);
        Assert.Equal(("bcd", "d"), (Now(), picked.Current));
        picked.Pick(order, "a", toggle: false, range: true); // from where the range began
        Assert.Equal("ab", Now());
        picked.Pick(order, "e", toggle: true, range: false);
        picked.Pick(order, "a", toggle: true, range: false);
        Assert.Equal("be", Now());
        picked.Keep(["a", "b", "c"]); // the others were deleted
        Assert.Equal(("b", 1), (Now(), picked.Count));
        picked.Pick(order, "c", toggle: false, range: false);
        Assert.Equal("c", Now());
    }

    [Fact]
    public void ASmallPicture_IsThePart_MixedByAlpha()
    {
        var pixels = new byte[400 * 200 * 4];
        for (var i = 0; i < 400 * 200; i++)
        {
            var right = i % 400 >= 200;
            (pixels[i * 4], pixels[(i * 4) + 1], pixels[(i * 4) + 3]) = (right ? (byte)0 : (byte)255, right ? (byte)255 : (byte)0, right && i % 2 == 1 ? (byte)0 : (byte)255);
        }

        var image = new Image(400, 200, pixels);
        var (width, height, small) = AssetPreview.Small(image, null);
        Assert.Equal((128, 64, 128 * 64 * 4), (width, height, small.Length));
        Assert.Equal((255, 0, 255), (small[0], small[1], small[3]));
        (width, height, small) = AssetPreview.Small(image, new Rect(200, 0, 16, 32)); // small already: as it is
        Assert.Equal((16, 32), (width, height));
        Assert.Equal((0, 255, 255, 0, 0), (small[0], small[1], small[3], small[5], small[7]));
        Assert.Equal((1, 1), (AssetPreview.Small(image, new Rect(9999, 9999, 50, 50)) is var (w, h, _) ? (w, h) : default)); // a part outside of it
    }

    [Fact]
    public void APrefab_ShowsItsFirstSprite()
    {
        var file = Path.GetTempFileName();
        try
        {
            var texture = Guid.NewGuid();
            File.WriteAllText(file, $$"""{ "gameObjects": [ { "components": [ { "type": "Borealise.Engine.Transform", "data": {} } ] }, { "components": [ { "type": "Borealise.Engine.SpriteRenderer", "data": { "texture": "asset:{{texture}}", "sourceRect": { "x": 16, "y": 0, "width": 16, "height": 24 } } } ] } ] }""");
            Assert.Equal(new AssetPreview(texture, new Rect(16, 0, 16, 24)), AssetPreview.Of(AssetTypes.Prefab, file));
            File.WriteAllText(file, "not json");
            Assert.Null(AssetPreview.Of(AssetTypes.Prefab, file));
            Assert.Null(AssetPreview.Of(AssetTypes.Animation, file));
            Assert.Null(AssetPreview.Of(AssetTypes.Audio, file));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
