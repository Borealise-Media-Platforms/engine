// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine.Editor.Services;

/// <summary>A rectangle of cells of a tilemap.</summary>
public readonly record struct TileArea(int X, int Y, int Width, int Height)
{
    /// <summary>From one corner to the other, both included.</summary>
    public static TileArea Between((int X, int Y) a, (int X, int Y) b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X) + 1, Math.Abs(a.Y - b.Y) + 1);

    public bool Contains((int X, int Y) cell) => cell.X >= X && cell.Y >= Y && cell.X < X + Width && cell.Y < Y + Height;

    public IEnumerable<(int X, int Y)> Cells()
    {
        for (var y = Y; y < Y + Height; y++)
        {
            for (var x = X; x < X + Width; x++)
            {
                yield return (x, y);
            }
        }
    }
}

/// <summary>A piece of map to paint with: one tile, some picked together in the palette, or a part of a map.</summary>
public sealed class TileStamp
{
    private readonly Dictionary<(int X, int Y), TileCell> _cells;

    /// <param name="cells">Counted from its bottom-left corner; places without a cell leave the map as it is.</param>
    public TileStamp(int width, int height, IEnumerable<TileCell> cells)
    {
        (Width, Height) = (Math.Max(1, width), Math.Max(1, height));
        _cells = cells.Where(c => c.Tile >= 0).ToDictionary(c => (c.X, c.Y));
    }

    public int Width { get; }

    public int Height { get; }

    public IReadOnlyCollection<TileCell> Cells => _cells.Values;

    public TileCell? At(int x, int y) => _cells.TryGetValue((x, y), out var cell) ? cell : null;

    public static TileStamp Of(int tile, TileTurn turn = TileTurn.None) => new(1, 1, [new TileCell(0, 0, tile) { Turn = turn }]);

    /// <summary>A rectangle of the sheet, from one tile to another.</summary>
    public static TileStamp FromSheet(int from, int to, int columns)
    {
        var area = TileArea.Between((from % columns, from / columns), (to % columns, to / columns));
        return new TileStamp(area.Width, area.Height, area.Cells().Select(c => new TileCell(c.X - area.X, area.Height - 1 - (c.Y - area.Y), (c.Y * columns) + c.X))); // the sheet counts down
    }

    public static TileStamp FromMap(Tilemap map, TileArea area)
    {
        ArgumentNullException.ThrowIfNull(map);
        return new TileStamp(area.Width, area.Height, area.Cells().Select(c => map.GetCell(c.X, c.Y) with { X = c.X - area.X, Y = c.Y - area.Y }));
    }

    public TileStamp Turned(TileTurn turn)
    {
        var swap = (turn & TileTurn.Swap) != 0;
        var (width, height) = swap ? (Height, Width) : (Width, Height);
        return new TileStamp(width, height, _cells.Values.Select(c =>
        {
            var (x, y) = swap ? (Height - 1 - c.Y, Width - 1 - c.X) : (c.X, c.Y);
            return c with { X = (turn & TileTurn.FlipX) != 0 ? width - 1 - x : x, Y = (turn & TileTurn.FlipY) != 0 ? height - 1 - y : y, Turn = c.Turn.Then(turn) };
        }));
    }
}
