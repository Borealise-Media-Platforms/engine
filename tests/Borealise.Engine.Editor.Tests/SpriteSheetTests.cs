// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Tests;

public sealed class SpriteSheetTests
{
    [Fact]
    public void CellsWithAMarginAndSpacing_AreFoundWhereTheyAre()
    {
        var sheet = new SpriteSheet(2 + (3 * 16) + (2 * 4) + 2, 20, 16, 16, Margin: 2, Spacing: 4);

        Assert.Equal((3, 1), (sheet.Columns, sheet.Rows));
        Assert.Equal(new Rect(22, 2, 16, 16), sheet.CellRect(1));
        Assert.Equal(1, sheet.CellAt(23f, 5f));
        Assert.Null(sheet.CellAt(19f, 5f)); // between two cells
        Assert.Null(sheet.CellAt(1f, 5f));
    }

    [Fact]
    public void CutsOfOneSizeInAGrid_MakeAnAnimation_ThatShowsExactlyThem()
    {
        Rect[] cuts = [new(41, 1, 16, 24), new(1, 1, 16, 24), new(21, 29, 16, 24)]; // a margin of 1 and 4 between them

        var (sheet, cells) = Assert.NotNull(SpriteSheet.Of(60, 60, cuts));
        var clip = SpriteAnimationClip.Parse(sheet.ClipJson(Guid.NewGuid(), cells), "cuts");

        Assert.Equal(cuts, Enumerable.Range(0, clip.Frames.Count).Select(clip.FrameRect));
    }

    [Fact]
    public void CutsOfOtherSizes_OrInNoGrid_MakeNone()
    {
        Assert.Null(SpriteSheet.Of(64, 64, [new(0, 0, 16, 16), new(16, 0, 16, 17)]));
        Assert.Null(SpriteSheet.Of(64, 64, [new(0, 0, 16, 16), new(17, 0, 16, 16), new(35, 0, 16, 16)]));
        Assert.Null(SpriteSheet.Of(64, 64, []));
    }
}
