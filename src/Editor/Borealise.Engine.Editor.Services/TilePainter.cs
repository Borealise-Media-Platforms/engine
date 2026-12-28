// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine.Editor.Services;

/// <summary>What a press in the Scene view does with the tile.</summary>
public enum TileTool
{
    Brush,
    Line,
    Rectangle,
    Fill,

    /// <summary>Takes a piece of the map: to move, copy, turn or delete it.</summary>
    Select,
}

/// <summary>Brush state and painting for tilemaps in the Scene view (UI-free).</summary>
public sealed class TilePainter
{
    private (Guid Map, TileArea Area)? _selected;

    /// <summary>What the brush paints; null erases.</summary>
    public TileStamp? Stamp { get; set; } = TileStamp.Of(0);

    /// <summary>Sheet index of the stamp's one tile; -1 when it erases, -2 when it has several.</summary>
    public int Tile
    {
        get => Stamp is null ? -1 : Stamp is { Width: 1, Height: 1 } && Stamp.At(0, 0) is { } cell ? cell.Tile : -2;
        set => Stamp = value < 0 ? null : TileStamp.Of(value);
    }

    /// <summary>The auto tiles the brush paints with, by their place in the map's; null: <see cref="Stamp"/> as it is.</summary>
    public int? Auto { get; set; }

    public TileTool Tool { get; set; }

    /// <summary>Scene-view clicks paint the selected tilemap instead of selecting.</summary>
    public bool Active { get; set; }

    /// <summary>The piece copied last.</summary>
    public TileStamp? Clipboard { get; private set; }

    /// <summary>The auto tiles painted with on this tilemap, or null.</summary>
    public AutoTile? AutoOf(Tilemap tilemap)
    {
        ArgumentNullException.ThrowIfNull(tilemap);
        return Auto is { } at && at < tilemap.Tiles.AutoTiles.Count ? tilemap.Tiles.AutoTiles[at] : null;
    }

    /// <summary>
    /// The cells a press would paint, a tile of -1 for those it clears; nothing is painted yet. A stamp repeats itself over a line, a
    /// rectangle or a stroke, from where that began.
    /// </summary>
    /// <param name="start">Where the button went down.</param>
    /// <param name="from">Where the mouse was the last time: only the brush goes on from there.</param>
    public IReadOnlyList<TileCell> Plan(Tilemap tilemap, TileTool tool, (int X, int Y) start, (int X, int Y) from, (int X, int Y) to, bool erase)
    {
        ArgumentNullException.ThrowIfNull(tilemap);
        switch (tool)
        {
            case TileTool.Rectangle:
                var area = TileArea.Between(start, to);
                return Pattern(tilemap, area.Cells(), (area.X, area.Y + area.Height), erase);
            case TileTool.Fill:
                return Region(tilemap, start) is { } region ? Pattern(tilemap, region, start, erase) : [];
            default:
                var line = tool == TileTool.Line;
                var (width, height) = Size(tilemap);
                var corner = (X: -((width - 1) / 2), Y: -((height - 1) / 2)); // the mouse is in the middle of the stamp
                var cells = Along(line ? start : from, to).SelectMany(c => new TileArea(c.X + corner.X, c.Y + corner.Y, width, height).Cells()).Distinct();
                return Pattern(tilemap, cells, (start.X + corner.X, start.Y + corner.Y + height), erase);
        }
    }

    /// <summary>Whether a fill that begins there ends somewhere: an empty place no tiles close off does not.</summary>
    public static bool IsClosed(Tilemap tilemap, (int X, int Y) at) => Region(tilemap, at) is not null;

    /// <summary>Paints these cells, and fits the edges and corners when it paints with auto tiles. Returns how many of them changed.</summary>
    public int Paint(Tilemap tilemap, IReadOnlyList<TileCell> cells)
    {
        ArgumentNullException.ThrowIfNull(tilemap);
        ArgumentNullException.ThrowIfNull(cells);
        var auto = AutoOf(tilemap);
        var columns = tilemap.Tiles.Columns;
        var changes = cells.Where(c => tilemap.GetCell(c.X, c.Y) is var old && (c.Tile < 0 ? old.Tile >= 0 : auto is not null ? !auto.Has(old.Tile, columns) : old != c)).ToList();
        if (changes.Count > 0 && tilemap.SetTiles(changes) && auto is not null)
        {
            tilemap.FitAuto(auto, changes.SelectMany(c => new TileArea(c.X - 1, c.Y - 1, 3, 3).Cells()).Distinct());
        }

        return changes.Count;
    }

    /// <summary>Takes the tile at a cell to paint with. False when there is none.</summary>
    public bool Pick(Tilemap tilemap, TileArea area)
    {
        var stamp = TileStamp.FromMap(tilemap, area);
        if (stamp.Cells.Count == 0)
        {
            return false;
        }

        (Stamp, Auto) = (stamp, null);
        return true;
    }

    /// <summary>The piece selected on this tilemap.</summary>
    public TileArea? SelectionOn(Tilemap? tilemap) => tilemap is not null && _selected is { } selected && selected.Map == tilemap.GameObject.Id ? selected.Area : null;

    public void Select(Tilemap tilemap, TileArea? area)
    {
        ArgumentNullException.ThrowIfNull(tilemap);
        _selected = area is { } cells ? (tilemap.GameObject.Id, cells) : null;
    }

    /// <summary>Keeps the selected piece for <see cref="Paste"/>.</summary>
    public bool Copy(Tilemap tilemap)
    {
        if (SelectionOn(tilemap) is not { } area || TileStamp.FromMap(tilemap, area) is not { Cells.Count: > 0 } stamp)
        {
            return false;
        }

        Clipboard = stamp;
        return true;
    }

    /// <summary>The copied piece hangs on the mouse: a click puts it down.</summary>
    public bool Paste()
    {
        if (Clipboard is null)
        {
            return false;
        }

        (Stamp, Auto, Tool, Active) = (Clipboard, null, TileTool.Brush, true);
        return true;
    }

    /// <summary>Clears the selected piece. Returns how many cells changed.</summary>
    public int Delete(Tilemap tilemap) =>
        SelectionOn(tilemap) is { } area ? Change(tilemap, area.Cells().ToDictionary(c => c, c => new TileCell(c.X, c.Y, -1))) : 0;

    /// <summary>Moves the selected piece, over what is there. Its empty cells cover nothing.</summary>
    public int Move(Tilemap tilemap, int right, int up)
    {
        if (SelectionOn(tilemap) is not { } area || (right, up) == (0, 0))
        {
            return 0;
        }

        return Replace(tilemap, area, TileStamp.FromMap(tilemap, area), area.X + right, area.Y + up);
    }

    /// <summary>Turns what the brush paints, or the selected piece when there is one. Returns how many cells of the map changed.</summary>
    public int Turn(Tilemap tilemap, TileTurn turn)
    {
        if (Tool != TileTool.Select)
        {
            Stamp = Stamp?.Turned(turn);
            return 0;
        }

        return SelectionOn(tilemap) is { } area ? Replace(tilemap, area, TileStamp.FromMap(tilemap, area).Turned(turn), area.X, area.Y) : 0;
    }

    private int Replace(Tilemap tilemap, TileArea area, TileStamp stamp, int x, int y)
    {
        var changes = area.Cells().ToDictionary(c => c, c => new TileCell(c.X, c.Y, -1));
        foreach (var cell in stamp.Cells)
        {
            changes[(x + cell.X, y + cell.Y)] = cell with { X = x + cell.X, Y = y + cell.Y };
        }

        Select(tilemap, new TileArea(x, y, stamp.Width, stamp.Height));
        return Change(tilemap, changes);
    }

    private static int Change(Tilemap tilemap, Dictionary<(int X, int Y), TileCell> changes)
    {
        var real = changes.Values.Where(c => tilemap.GetCell(c.X, c.Y) != c).ToList();
        tilemap.SetTiles(real);
        return real.Count;
    }

    private (int Width, int Height) Size(Tilemap tilemap) => AutoOf(tilemap) is null && Stamp is { } stamp ? (stamp.Width, stamp.Height) : (1, 1);

    /// <param name="top">The left end of the line above the pattern's first row: it is laid from the top left, as one reads.</param>
    private List<TileCell> Pattern(Tilemap tilemap, IEnumerable<(int X, int Y)> cells, (int X, int Y) top, bool erase)
    {
        static int Around(int at, int size) => ((at % size) + size) % size;
        if (erase || (Stamp is null && AutoOf(tilemap) is null))
        {
            return [.. cells.Select(c => new TileCell(c.X, c.Y, -1))];
        }

        if (AutoOf(tilemap) is { } auto)
        {
            var middle = auto.Middle(tilemap.Tiles.Columns);
            return [.. cells.Select(c => new TileCell(c.X, c.Y, middle))];
        }

        var stamp = Stamp!;
        return [.. cells.Select(c => stamp.At(Around(c.X - top.X, stamp.Width), Around(c.Y - top.Y, stamp.Height)) is { } cell ? cell with { X = c.X, Y = c.Y } : default(TileCell?)).OfType<TileCell>()];
    }

    /// <summary>The cells a straight line goes through, without gaps.</summary>
    private static IEnumerable<(int X, int Y)> Along((int X, int Y) from, (int X, int Y) to)
    {
        var steps = Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y));
        for (var i = 0; i <= steps; i++)
        {
            var t = steps == 0 ? 0f : (float)i / steps;
            yield return ((int)MathF.Round(from.X + ((to.X - from.X) * t)), (int)MathF.Round(from.Y + ((to.Y - from.Y) * t)));
        }
    }

    /// <summary>A cell and every one like it that touches it, sideways or up and down; null for an empty place without an end.</summary>
    private static HashSet<(int X, int Y)>? Region(Tilemap tilemap, (int X, int Y) start)
    {
        ArgumentNullException.ThrowIfNull(tilemap);
        var tiles = tilemap.EnumerateTiles().ToList();
        if (tiles.Count == 0)
        {
            return null;
        }

        var old = tilemap.GetTile(start.X, start.Y);
        var (left, right, bottom, top) = (tiles.Min(t => t.X), tiles.Max(t => t.X), tiles.Min(t => t.Y), tiles.Max(t => t.Y));
        var found = new HashSet<(int X, int Y)> { start };
        var next = new Queue<(int X, int Y)>(found);
        while (next.TryDequeue(out var cell))
        {
            if (cell.X < left || cell.X > right || cell.Y < bottom || cell.Y > top)
            {
                return null; // outside of all tiles: only an empty place gets there
            }

            foreach (var beside in new[] { (cell.X - 1, cell.Y), (cell.X + 1, cell.Y), (cell.X, cell.Y - 1), (cell.X, cell.Y + 1) })
            {
                if (tilemap.GetTile(beside.Item1, beside.Item2) == old && found.Add(beside))
                {
                    next.Enqueue(beside);
                }
            }
        }

        return found;
    }
}
