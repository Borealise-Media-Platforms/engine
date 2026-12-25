// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>What a press in the Scene view does with the tile.</summary>
public enum TileTool
{
    Brush,
    Rectangle,
    Fill,
}

/// <summary>Brush state and painting for tilemaps in the Scene view (UI-free).</summary>
public sealed class TilePainter
{
    /// <summary>Sheet index painted by the brush; -1 erases.</summary>
    public int Tile { get; set; }

    /// <summary>The auto tiles the brush paints with, by their place in <see cref="Tilemap.AutoTiles"/>; null: <see cref="Tile"/> as it is.</summary>
    public int? Auto { get; set; }

    public TileTool Tool { get; set; }

    /// <summary>Scene-view clicks paint the selected tilemap instead of selecting.</summary>
    public bool Active { get; set; }

    /// <summary>The auto tiles painted with on this tilemap, or null.</summary>
    public AutoTile? AutoOf(Tilemap tilemap)
    {
        ArgumentNullException.ThrowIfNull(tilemap);
        return Auto is { } at && at < tilemap.AutoTiles.Count ? tilemap.AutoTiles[at] : null;
    }

    /// <summary>What a press paints: nothing with <paramref name="erase"/>, the middle of the auto tiles, or the tile.</summary>
    public int Paints(Tilemap tilemap, bool erase) => erase ? -1 : AutoOf(tilemap)?.Middle(tilemap.Columns) ?? Tile;

    /// <summary>After painting with auto tiles: the edges and corners. Returns how many cells the whole press changed.</summary>
    public int Fitted(Tilemap tilemap, int cells) => cells > 0 && AutoOf(tilemap) is { } auto && tilemap.FitAuto(auto) ? cells + 1 : cells;

    /// <summary>
    /// Paints every cell the segment from <paramref name="from"/> to <paramref name="to"/> passes through (a drag
    /// between two frames), so fast strokes leave no gaps. Returns the number of cells that changed.
    /// </summary>
    public static int Stroke(Tilemap tilemap, Vector2 from, Vector2 to, int tile)
    {
        ArgumentNullException.ThrowIfNull(tilemap);
        var start = tilemap.WorldToCell(from);
        var end = tilemap.WorldToCell(to);
        var steps = Math.Max(Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y));
        var changed = 0;
        (int, int)? last = null;
        for (var i = 0; i <= steps; i++)
        {
            var t = steps == 0 ? 0f : (float)i / steps;
            var cell = ((int)MathF.Round(start.X + ((end.X - start.X) * t)), (int)MathF.Round(start.Y + ((end.Y - start.Y) * t)));
            if (cell != last && tilemap.SetTile(cell.Item1, cell.Item2, tile))
            {
                changed++;
            }

            last = cell;
        }

        return changed;
    }

    /// <summary>Paints every cell of the rectangle between two corners, both included. Returns the number of cells that changed.</summary>
    public static int Rectangle(Tilemap tilemap, Vector2 from, Vector2 to, int tile)
    {
        ArgumentNullException.ThrowIfNull(tilemap);
        var ((x1, y1), (x2, y2)) = (tilemap.WorldToCell(from), tilemap.WorldToCell(to));
        var changed = 0;
        for (var y = Math.Min(y1, y2); y <= Math.Max(y1, y2); y++)
        {
            for (var x = Math.Min(x1, x2); x <= Math.Max(x1, x2); x++)
            {
                changed += tilemap.SetTile(x, y, tile) ? 1 : 0;
            }
        }

        return changed;
    }

    /// <summary>
    /// Paints the cell at <paramref name="at"/> and every one like it that touches it, sideways or up and down. Returns the number
    /// of cells that changed; -1, and nothing painted, for an empty place no tiles close off, which has no end.
    /// </summary>
    public static int Fill(Tilemap tilemap, Vector2 at, int tile)
    {
        ArgumentNullException.ThrowIfNull(tilemap);
        var start = tilemap.WorldToCell(at);
        var old = tilemap.GetTile(start.X, start.Y);
        if (old == tile)
        {
            return 0;
        }

        var tiles = tilemap.EnumerateTiles().ToList();
        if (tiles.Count == 0)
        {
            return -1;
        }

        var (left, right, bottom, top) = (tiles.Min(t => t.X), tiles.Max(t => t.X), tiles.Min(t => t.Y), tiles.Max(t => t.Y));
        var found = new HashSet<(int X, int Y)> { start };
        var next = new Queue<(int X, int Y)>(found);
        while (next.TryDequeue(out var cell))
        {
            if (cell.X < left || cell.X > right || cell.Y < bottom || cell.Y > top)
            {
                return -1; // outside of all tiles: only an empty place gets there
            }

            foreach (var beside in new[] { (cell.X - 1, cell.Y), (cell.X + 1, cell.Y), (cell.X, cell.Y - 1), (cell.X, cell.Y + 1) })
            {
                if (tilemap.GetTile(beside.Item1, beside.Item2) == old && found.Add(beside))
                {
                    next.Enqueue(beside);
                }
            }
        }

        foreach (var (x, y) in found)
        {
            tilemap.SetTile(x, y, tile);
        }

        return found.Count;
    }
}
