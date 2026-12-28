// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>A texture and how it is cut into cells, counted from the top left: of a tile set, a tilemap, a sprite animation (UI-free).</summary>
public readonly record struct SheetGrid(Guid Texture, int CellWidth, int CellHeight, int Columns, int Margin = 0, int Spacing = 0)
{
    public static SheetGrid Of(TileSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        return new SheetGrid(set.Texture.Guid, set.TileWidth, set.TileHeight, set.Columns, set.Margin, set.Spacing);
    }

    /// <summary>The cells a picture of this size seems to be made of.</summary>
    public static SheetGrid Guess(Guid texture, int width, int height)
    {
        var sheet = SpriteSheet.Guess(width, height);
        return new SheetGrid(texture, sheet.CellWidth, sheet.CellHeight, sheet.Columns);
    }

    /// <summary>As many columns as a picture so wide has room for.</summary>
    public SheetGrid Fitted(int width) => this with { Columns = Math.Max(1, (width - Margin + Spacing) / Math.Max(1, CellWidth + Spacing)) };

    /// <summary>Whole rows in a picture <paramref name="height"/> texels high (at least one).</summary>
    public int RowsIn(int height) => Math.Max(1, (height - Margin + Spacing) / Math.Max(1, CellHeight + Spacing));

    /// <summary>Texel rectangle of a cell.</summary>
    public Rect Cell(int index) => new(Margin + (index % Math.Max(1, Columns) * (CellWidth + Spacing)), Margin + (index / Math.Max(1, Columns) * (CellHeight + Spacing)), CellWidth, CellHeight);

    /// <summary>The rows of a picture that have something in them, each with its cells that are not empty: usually one movement a row.</summary>
    public IReadOnlyList<(int Row, IReadOnlyList<int> Cells)> Rows(Image image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var grid = this;
        return [.. Enumerable.Range(0, RowsIn(image.Height))
            .Select(row => (Row: row, Cells: (IReadOnlyList<int>)[.. Enumerable.Range(row * grid.Columns, grid.Columns).Where(cell => grid.HasSomething(image, cell))]))
            .Where(r => r.Cells.Count > 0)];
    }

    private bool HasSomething(Image image, int index)
    {
        var cell = Cell(index);
        for (var y = (int)cell.Y; y < Math.Min(image.Height, cell.Y + cell.Height); y++)
        {
            for (var x = (int)cell.X; x < Math.Min(image.Width, cell.X + cell.Width); x++)
            {
                if (image.Pixels[(((y * image.Width) + x) * 4) + 3] > 0)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
