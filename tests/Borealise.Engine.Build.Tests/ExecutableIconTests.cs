// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-05.

using Borealise.Engine.Build;
using Borealise.Engine.Graphics.Svg;

namespace Borealise.Engine.Build.Tests;

public sealed class ExecutableIconTests
{
    [Fact]
    public void TheEnginesIcon_BecomesAnIcoFile_WithEveryStandardSize_UpTo256()
    {
        var ico = ExecutableIcon.Encode(EngineLogo.Icon(256));
        using var reader = new BinaryReader(new MemoryStream(ico));

        Assert.Equal((0, 1), (reader.ReadUInt16(), reader.ReadUInt16()));
        var count = reader.ReadUInt16();
        var sizes = new List<int>();
        for (var i = 0; i < count; i++)
        {
            var width = reader.ReadByte();
            sizes.Add(width == 0 ? 256 : width);
            reader.ReadBytes(7);
            var (length, offset) = (reader.ReadInt32(), reader.ReadInt32());
            Assert.True(offset + length <= ico.Length);
            Assert.Equal(40, BitConverter.ToInt32(ico, offset)); // a BITMAPINFOHEADER
        }

        Assert.Equal([256, 128, 64, 48, 32, 24, 16], sizes);
    }

    [Fact]
    public void TheEnginesIcon_IsOpaqueAndDark_AtTheCentreOfItsTile_WithTheWhiteMark()
    {
        var icon = EngineLogo.Icon(64);
        Assert.Equal((64, 64), (icon.Width, icon.Height));
        Assert.Equal(255, icon.Pixels[((32 * 64) + 2) * 4 + 3]); // the tile's left edge, halfway down
        Assert.Contains(Enumerable.Range(0, 64 * 64), i => icon.Pixels[i * 4] > 240 && icon.Pixels[(i * 4) + 3] > 240);
    }
}
