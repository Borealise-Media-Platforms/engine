// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Newtonsoft.Json;

namespace Borealise.Engine;

/// <summary>
/// Tiles that belong together (grass with its edges and corners) of a <see cref="Tilemap"/>: painted as one, each cell takes the
/// picture its neighbours ask for. In the sheet they are a block of 3 x 3 tiles, the corners outside and the middle inside, as
/// most packs draw them; a fourth column and row hold the pieces one tile wide.
/// </summary>
public sealed class AutoTile
{
    private int _first;
    private int _size = 3;
    private int _insideCorners = -1;

    public string Name { get; set; } = "Ground";

    /// <summary>Sheet index of the block's top-left tile.</summary>
    public int First { get => _first; set => _first = Math.Max(0, value); }

    /// <summary>3 or 4 tiles across and down. The fourth column is a strip going up and down, the fourth row one going sideways, their corner a single tile.</summary>
    public int Size { get => _size; set => _size = Math.Clamp(value, 3, 4); }

    /// <summary>
    /// Sheet index of the top-left one of 2 x 2 tiles for corners that go inwards, laid out as around a hole: the first one misses its
    /// bottom right. -1: there are none, and the middle tile is used.
    /// </summary>
    public int InsideCorners { get => _insideCorners; set => _insideCorners = Math.Max(-1, value); }

    /// <summary>More pictures for the middle (a flower, a stone), sprinkled in: always the same ones in the same cells.</summary>
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<int> Middles { get; set; } = [];

    /// <summary>How many of the middle cells get one of <see cref="Middles"/>, from 0 to 1.</summary>
    public float Sprinkle { get; set; } = 0.15f;

    /// <summary>The middle tile, which stands for all of them in a palette.</summary>
    public int Middle(int columns) => _first + columns + 1;

    /// <summary>Whether a sheet index is one of these tiles.</summary>
    public bool Has(int tile, int columns) => tile >= 0 && (In(tile, _first, _size, columns) || (_insideCorners >= 0 && In(tile, _insideCorners, 2, columns)) || Middles.Contains(tile));

    /// <summary>The tile for a cell, by which of its eight neighbours are of the same kind.</summary>
    public int Fit(int x, int y, int columns, Func<int, int, bool> same)
    {
        ArgumentNullException.ThrowIfNull(same);
        var (left, right, up, down) = (same(x - 1, y), same(x + 1, y), same(x, y + 1), same(x, y - 1));
        var (column, row) = (Along(left, right), Along(up, down));
        if (left && right && up && down)
        {
            if (_insideCorners >= 0)
            {
                var corner = !same(x + 1, y - 1) ? 0 : !same(x - 1, y - 1) ? 1 : !same(x + 1, y + 1) ? columns : !same(x - 1, y + 1) ? columns + 1 : -1;
                if (corner >= 0)
                {
                    return _insideCorners + corner;
                }
            }

            var chance = Scatter(x, y);
            return Middles.Count > 0 && chance % 1000 < Sprinkle * 1000 ? Middles[(int)(chance / 1000 % (uint)Middles.Count)] : Middle(columns);
        }

        return _first + (row * columns) + column;
    }

    /// <summary>First, middle or last of a row of cells, or alone.</summary>
    private int Along(bool before, bool after) => (before, after) switch
    {
        (false, true) => 0,
        (true, false) => 2,
        (true, true) => 1,
        _ => _size == 4 ? 3 : 1,
    };

    private static bool In(int tile, int first, int size, int columns) =>
        tile >= first && (tile - first) / columns < size && (tile - first) % columns < size && tile % columns >= first % columns;

    private static uint Scatter(int x, int y)
    {
        var hash = unchecked(((uint)x * 374761393u) + ((uint)y * 668265263u));
        hash = unchecked((hash ^ (hash >> 13)) * 1274126177u);
        return hash ^ (hash >> 16);
    }
}

/// <summary>A tile of a <see cref="Tilemap"/> that moves (water, torches): every cell with it shows the frames one after the other.</summary>
public sealed class TileAnimation
{
    private float _framesPerSecond = 6f;

    /// <summary>The tile that is painted.</summary>
    public int Tile { get; set; }

    /// <summary>Sheet indices, shown in this order, over and over.</summary>
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<int> Frames { get; set; } = [];

    public float FramesPerSecond { get => _framesPerSecond; set => _framesPerSecond = float.IsFinite(value) ? Math.Clamp(value, 0f, 120f) : 0f; }

    public int At(double seconds) => Frames.Count == 0 ? Tile : Frames[(int)(Math.Max(0, seconds) * _framesPerSecond % Frames.Count)];
}
