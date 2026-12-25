// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

/// <summary>A texture cut into equal cells, counted from the top-left corner (UI-free).</summary>
public readonly record struct SpriteSheet(int Width, int Height, int CellWidth, int CellHeight)
{
    public int Columns => Math.Max(1, Width / Math.Max(1, CellWidth));

    public int Rows => Math.Max(1, Height / Math.Max(1, CellHeight));

    public Rect CellRect(int index) => new(index % Columns * CellWidth, index / Columns * CellHeight, CellWidth, CellHeight);

    /// <summary>The cell at a point of the texture; null outside, or in a rest at the edge too small for a cell.</summary>
    public int? CellAt(float x, float y)
    {
        var (column, row) = ((int)MathF.Floor(x / Math.Max(1, CellWidth)), (int)MathF.Floor(y / Math.Max(1, CellHeight)));
        return column >= 0 && column < Columns && row >= 0 && row < Rows ? (row * Columns) + column : null;
    }

    /// <summary>A strip of squares is cut into them; another texture into cells of 16, or taken whole when that does not fit.</summary>
    public static SpriteSheet Guess(int width, int height)
    {
        var (longer, shorter) = (Math.Max(width, height), Math.Max(1, Math.Min(width, height)));
        var (cellWidth, cellHeight) = longer > shorter && longer % shorter == 0 ? (shorter, shorter) : width % 16 == 0 && height % 16 == 0 ? (16, 16) : (width, height);
        return new SpriteSheet(width, height, cellWidth, cellHeight);
    }

    /// <summary>A sprite animation of <paramref name="frames"/>, as its file's text.</summary>
    public string ClipJson(Guid texture, IReadOnlyList<int> frames, float frameRate = 10f)
    {
        ArgumentNullException.ThrowIfNull(frames);
        return new JObject
        {
            ["schemaVersion"] = SpriteAnimationClip.CurrentSchemaVersion,
            ["texture"] = new AssetRef(texture).ToString(),
            ["frameWidth"] = CellWidth,
            ["frameHeight"] = CellHeight,
            ["columns"] = Columns,
            ["frames"] = new JArray(frames),
            ["frameRate"] = frameRate,
            ["loop"] = true,
        }.ToString();
    }
}
