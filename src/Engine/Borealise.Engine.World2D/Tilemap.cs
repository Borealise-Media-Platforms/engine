// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>One painted cell: grid coordinates and sheet index.</summary>
public readonly record struct TileCell(int X, int Y, int Tile);

/// <summary>
/// A grid of tiles from one sprite sheet, laid out like animation clips: sheet index <c>n</c> is at column
/// <c>n % Columns</c>, row <c>n / Columns</c> from the image's top-left, after <see cref="Margin"/> and with
/// <see cref="Spacing"/> between tiles (sheets such as Kenney's leave a 1 texel gap). Cell (0, 0) has its bottom-left corner at the
/// GameObject's position; +x is right, +y is up, in local units of <see cref="CellSize"/>. Cells are sparse: only
/// painted cells are stored and rendered.
/// </summary>
[ComponentId("Borealise.Engine.Tilemap")]
public sealed class Tilemap : Component, IFades
{
    private readonly Dictionary<(int X, int Y), int> _tiles = [];
    private int _tileWidth = 16;
    private int _tileHeight = 16;
    private int _columns = 1;
    private int _margin;
    private int _spacing;
    private Vector2 _cellSize = Vector2.One;

    [SerializeField]
    [AssetType(AssetTypes.Texture)]
    public AssetRef Texture { get; set; }

    /// <summary>Tile size in the sheet, in texels.</summary>
    [SerializeField]
    public int TileWidth { get => _tileWidth; set => _tileWidth = Math.Max(1, value); }

    [SerializeField]
    public int TileHeight { get => _tileHeight; set => _tileHeight = Math.Max(1, value); }

    /// <summary>Tiles per row in the sheet.</summary>
    [SerializeField]
    public int Columns { get => _columns; set => _columns = Math.Max(1, value); }

    /// <summary>Texels between the sheet's top-left edge and its first tile.</summary>
    [SerializeField]
    public int Margin { get => _margin; set => _margin = Math.Max(0, value); }

    /// <summary>Texels between neighbouring tiles in the sheet, across and down.</summary>
    [SerializeField]
    public int Spacing { get => _spacing; set => _spacing = Math.Max(0, value); }

    /// <summary>Cell size in local units.</summary>
    [SerializeField]
    public Vector2 CellSize { get => _cellSize; set => _cellSize = new Vector2(Math.Max(0.001f, value.X), Math.Max(0.001f, value.Y)); }

    [SerializeField]
    public Color Color { get; set; } = Color.White;

    /// <summary>How much of it is there, 0 to 1: the color's fourth part.</summary>
    float IFades.Alpha { get => Color.A; set => Color = Color with { A = value }; }

    [SerializeField]
    [AssetType(AssetTypes.Material)]
    public AssetRef Material { get; set; }

    /// <summary>Higher values draw on top (same scale as <see cref="SpriteRenderer.SortingOrder"/>).</summary>
    [SerializeField]
    public int SortingOrder { get; set; }

    /// <summary>Tiles painted as one, whose edges and corners fit themselves (<see cref="PaintAuto"/>, the palette in the editor).</summary>
    [SerializeField]
    [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
    public List<AutoTile> AutoTiles { get; set; } = [];

    /// <summary>Tiles that move.</summary>
    [SerializeField]
    [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
    public List<TileAnimation> Animations { get; set; } = [];

    /// <summary>Painted cells, sorted by row then column (stable files and diffs).</summary>
    [SerializeField]
    [HideInInspector] // painted in the Scene view
    [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)] // the getter returns a copy: always call the setter
    public IReadOnlyList<TileCell> Cells
    {
        get => [.. _tiles.OrderBy(t => t.Key.Y).ThenBy(t => t.Key.X).Select(t => new TileCell(t.Key.X, t.Key.Y, t.Value))];
        set
        {
            _tiles.Clear();
            foreach (var cell in value ?? [])
            {
                if (cell.Tile >= 0)
                {
                    _tiles[(cell.X, cell.Y)] = cell.Tile;
                }
            }

            Changed?.Invoke(this);
        }
    }

    public int Count => _tiles.Count;

    /// <summary>Raised after any tile changes (colliders rebuild from it).</summary>
    public event Action<Tilemap>? Changed;

    /// <summary>Sheet index at the cell, or -1 if empty.</summary>
    public int GetTile(int x, int y) => _tiles.GetValueOrDefault((x, y), -1);

    /// <summary>Paints a cell; a negative tile clears it. Returns true if the cell changed.</summary>
    public bool SetTile(int x, int y, int tile)
    {
        var changed = tile < 0 ? _tiles.Remove((x, y)) : !_tiles.TryGetValue((x, y), out var old) || old != tile;
        if (tile >= 0)
        {
            _tiles[(x, y)] = tile;
        }

        if (changed)
        {
            Changed?.Invoke(this);
        }

        return changed;
    }

    /// <summary>
    /// Paints a cell with the tiles called <paramref name="name"/> in <see cref="AutoTiles"/>, or takes it away, and fits the cells
    /// around it: dig a tunnel, build a wall. Returns true if anything changed.
    /// </summary>
    /// <exception cref="ArgumentException">The tilemap has no such tiles.</exception>
    public bool PaintAuto(int x, int y, string name, bool there = true)
    {
        var auto = AutoTiles.Find(a => a.Name == name) ?? throw new ArgumentException($"The tilemap has no auto tiles called '{name}'.", nameof(name));
        var has = auto.Has(GetTile(x, y), _columns);
        var changes = there ? has ? [] : new List<TileCell> { new(x, y, auto.Middle(_columns)) } : has ? [new(x, y, -1)] : [];
        return changes.Count > 0 && SetTiles(changes) | FitAuto(auto, Enumerable.Range(-1, 3).SelectMany(dy => Enumerable.Range(-1, 3).Select(dx => (x + dx, y + dy))));
    }

    /// <summary>Gives cells of <paramref name="auto"/> the edges and corners their neighbours ask for; all of the map's without <paramref name="cells"/>.</summary>
    public bool FitAuto(AutoTile auto, IEnumerable<(int X, int Y)>? cells = null)
    {
        ArgumentNullException.ThrowIfNull(auto);
        bool Same(int x, int y) => auto.Has(GetTile(x, y), _columns);
        return SetTiles([.. (cells ?? _tiles.Keys).Where(c => Same(c.X, c.Y)).Select(c => new TileCell(c.X, c.Y, auto.Fit(c.X, c.Y, _columns, Same)))]);
    }

    /// <summary>Paints many cells and raises <see cref="Changed"/> once; a negative tile clears one.</summary>
    public bool SetTiles(IReadOnlyCollection<TileCell> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var changed = false;
        foreach (var (x, y, tile) in cells)
        {
            if (GetTile(x, y) == Math.Max(-1, tile))
            {
                continue;
            }

            changed = true;
            if (tile < 0)
            {
                _tiles.Remove((x, y));
            }
            else
            {
                _tiles[(x, y)] = tile;
            }
        }

        if (changed)
        {
            Changed?.Invoke(this);
        }

        return changed;
    }

    /// <summary>What a tile shows at a time: itself, or a frame of its animation.</summary>
    public int Shown(int tile, double seconds) => Animations.Count == 0 ? tile : Animations.Find(a => a.Tile == tile)?.At(seconds) ?? tile;

    public void Clear()
    {
        _tiles.Clear();
        Changed?.Invoke(this);
    }

    /// <summary>Texel rectangle of a sheet index.</summary>
    public Rect SourceRect(int tile) =>
        new(_margin + tile % _columns * (_tileWidth + _spacing), _margin + tile / _columns * (_tileHeight + _spacing), _tileWidth, _tileHeight);

    /// <summary>Whole tile rows in a sheet <paramref name="textureHeight"/> texels high (at least one).</summary>
    public int RowsIn(int textureHeight) => Math.Max(1, (textureHeight - _margin + _spacing) / (_tileHeight + _spacing));

    /// <summary>The cell containing a world point.</summary>
    public (int X, int Y) WorldToCell(Vector2 world)
    {
        var local = (Vector2)Transform.WorldToLocalMatrix.MultiplyPoint3x4(new Vector3(world, 0f));
        return ((int)MathF.Floor(local.X / _cellSize.X), (int)MathF.Floor(local.Y / _cellSize.Y));
    }

    /// <summary>World position of a cell's bottom-left corner.</summary>
    public Vector2 CellToWorld(int x, int y) =>
        (Vector2)Transform.LocalToWorldMatrix.MultiplyPoint3x4(new Vector3(x * _cellSize.X, y * _cellSize.Y, 0f));

    public IEnumerable<TileCell> EnumerateTiles()
    {
        foreach (var ((x, y), tile) in _tiles)
        {
            yield return new TileCell(x, y, tile);
        }
    }
}
