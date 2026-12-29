// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace Borealise.Engine;

/// <summary>One painted cell: grid coordinates and sheet index.</summary>
public readonly record struct TileCell(int X, int Y, int Tile)
{
    /// <summary>Which way round it is painted.</summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public TileTurn Turn { get; init; }
}

/// <summary>
/// A grid of tiles from one sprite sheet, laid out like animation clips: sheet index <c>n</c> is at column
/// <c>n % Columns</c>, row <c>n / Columns</c> from the image's top-left, after <see cref="Margin"/> and with
/// <see cref="Spacing"/> between tiles (sheets such as Kenney's leave a 1 texel gap). Cell (0, 0) has its bottom-left corner at the
/// GameObject's position; +x is right, +y is up, in local units of <see cref="CellSize"/>. Cells are sparse: only
/// painted cells are stored and rendered.
/// </summary>
[ComponentId("Borealise.Engine.Tilemap")]
public sealed partial class Tilemap : Component, IFades
{
    private readonly Dictionary<(int X, int Y), (int Tile, TileTurn Turn)> _tiles = [];
    private readonly TileSet _own = new();
    private AssetRef _tileSet;
    private (ITextAssetReader Reader, int Revision, string Text, TileSet? Set)? _loaded;
    private int _tileWidth = 16;
    private int _tileHeight = 16;
    private int _columns = 1;
    private int _margin;
    private int _spacing;
    private Vector2 _cellSize = Vector2.One;

    /// <summary>A tile set to take the sheet, its grid, the auto tiles, the animations and the shapes from, instead of the settings here.</summary>
    [SerializeField]
    [AssetType(AssetTypes.TileSet)]
    public AssetRef TileSet
    {
        get => _tileSet;
        set
        {
            if (_tileSet != value)
            {
                (_tileSet, _loaded) = (value, null);
                Changed?.Invoke(this);
            }
        }
    }

    /// <summary>The tiles it is painted with: of <see cref="TileSet"/>, or its own settings when there is none or it cannot be read.</summary>
    public TileSet Tiles
    {
        get
        {
            if (Loaded() is { } set)
            {
                return set;
            }

            (_own.Texture, _own.TileWidth, _own.TileHeight, _own.Columns) = (Texture, _tileWidth, _tileHeight, _columns);
            (_own.Margin, _own.Spacing, _own.AutoTiles, _own.Animations) = (_margin, _spacing, AutoTiles, Animations);
            return _own;
        }
    }

    [SerializeField]
    [AssetType(AssetTypes.Texture, WholeOnly = true)]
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

    /// <summary>
    /// A sheet of the same layout whose colors say which way each pixel faces (red right, green up, blue out): <see cref="Light2D"/>s then
    /// show its bumps.
    /// </summary>
    [SerializeField]
    [AssetType(AssetTypes.Texture, WholeOnly = true)]
    public AssetRef NormalMap { get; set; }

    /// <summary>The project's layer it is drawn on. On one sorted by Y each row of tiles stands where its bottom is, so things walk behind walls and before them.</summary>
    [SerializeField]
    [SortingLayer]
    public int SortingLayer { get; set; }

    /// <summary>On a layer sorted by Y: how far above the bottom of a row it counts as standing.</summary>
    [SerializeField]
    public float SortingOffset { get; set; }

    /// <summary>Higher values draw on top (same scale as <see cref="SpriteRenderer.SortingOrder"/>).</summary>
    [SerializeField]
    public int SortingOrder { get; set; }

    /// <summary>Tiles painted as one, whose edges and corners fit themselves (<see cref="PaintAuto"/>, the palette in the editor).</summary>
    [SerializeField]
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<AutoTile> AutoTiles { get; set; } = [];

    /// <summary>Tiles that move.</summary>
    [SerializeField]
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<TileAnimation> Animations { get; set; } = [];

    /// <summary>Painted cells, sorted by row then column (stable files and diffs).</summary>
    [SerializeField]
    [HideInInspector] // painted in the Scene view
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)] // the getter returns a copy: always call the setter
    public IReadOnlyList<TileCell> Cells
    {
        get => [.. _tiles.OrderBy(t => t.Key.Y).ThenBy(t => t.Key.X).Select(t => new TileCell(t.Key.X, t.Key.Y, t.Value.Tile) { Turn = t.Value.Turn })];
        set
        {
            _tiles.Clear();
            foreach (var cell in value ?? [])
            {
                if (cell.Tile >= 0)
                {
                    _tiles[(cell.X, cell.Y)] = (cell.Tile, cell.Turn);
                }
            }

            Changed?.Invoke(this);
        }
    }

    public int Count => _tiles.Count;

    /// <summary>Raised after any tile changes (colliders rebuild from it).</summary>
    public event Action<Tilemap>? Changed;

    /// <summary>Sheet index at the cell, or -1 if empty.</summary>
    public int GetTile(int x, int y) => _tiles.TryGetValue((x, y), out var tile) ? tile.Tile : -1;

    /// <summary>The cell with its turn; its tile is -1 when it is empty.</summary>
    public TileCell GetCell(int x, int y) => _tiles.TryGetValue((x, y), out var tile) ? new TileCell(x, y, tile.Tile) { Turn = tile.Turn } : new TileCell(x, y, -1);

    /// <summary>The painted cell at a place in the world, or null.</summary>
    public TileCell? CellAt(Vector2 world) => WorldToCell(world) is var (x, y) && GetCell(x, y) is { Tile: >= 0 } cell ? cell : null;

    /// <summary>Whether the tile at a place in the world has a tag in its tile set.</summary>
    public bool HasTag(Vector2 world, string tag) => CellAt(world) is { } cell && Tiles.HasTag(cell.Tile, tag);

    /// <summary>Paints a cell; a negative tile clears it. Returns true if the cell changed.</summary>
    public bool SetTile(int x, int y, int tile, TileTurn turn = TileTurn.None)
    {
        var changed = Put(new TileCell(x, y, tile) { Turn = turn });
        if (changed)
        {
            Changed?.Invoke(this);
        }

        return changed;
    }

    private bool Put(TileCell cell)
    {
        if (cell.Tile < 0)
        {
            return _tiles.Remove((cell.X, cell.Y));
        }

        if (_tiles.TryGetValue((cell.X, cell.Y), out var old) && old == (cell.Tile, cell.Turn))
        {
            return false;
        }

        _tiles[(cell.X, cell.Y)] = (cell.Tile, cell.Turn);
        return true;
    }

    /// <summary>
    /// Paints a cell with the tiles called <paramref name="name"/> in <see cref="AutoTiles"/>, or takes it away, and fits the cells
    /// around it: dig a tunnel, build a wall. Returns true if anything changed.
    /// </summary>
    /// <exception cref="ArgumentException">The tilemap has no such tiles.</exception>
    public bool PaintAuto(int x, int y, string name, bool there = true)
    {
        var tiles = Tiles;
        var auto = tiles.AutoTiles.Find(a => a.Name == name) ?? throw new ArgumentException($"The tilemap has no auto tiles called '{name}'.", nameof(name));
        var has = auto.Has(GetTile(x, y), tiles.Columns);
        var changes = there ? has ? [] : new List<TileCell> { new(x, y, auto.Middle(tiles.Columns)) } : has ? [new(x, y, -1)] : [];
        return changes.Count > 0 && SetTiles(changes) | FitAuto(auto, Enumerable.Range(-1, 3).SelectMany(dy => Enumerable.Range(-1, 3).Select(dx => (x + dx, y + dy))));
    }

    /// <summary>Gives cells of <paramref name="auto"/> the edges and corners their neighbours ask for; all of the map's without <paramref name="cells"/>.</summary>
    public bool FitAuto(AutoTile auto, IEnumerable<(int X, int Y)>? cells = null)
    {
        ArgumentNullException.ThrowIfNull(auto);
        var columns = Tiles.Columns;
        bool Same(int x, int y) => auto.Has(GetTile(x, y), columns);
        return SetTiles([.. (cells ?? _tiles.Keys).Where(c => Same(c.X, c.Y)).Select(c => new TileCell(c.X, c.Y, auto.Fit(c.X, c.Y, columns, Same)))]);
    }

    /// <summary>Paints many cells and raises <see cref="Changed"/> once; a negative tile clears one.</summary>
    public bool SetTiles(IReadOnlyCollection<TileCell> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var changed = false;
        foreach (var cell in cells)
        {
            changed |= Put(cell);
        }

        if (changed)
        {
            Changed?.Invoke(this);
        }

        return changed;
    }

    /// <summary>What a tile shows at a time: itself, or a frame of its animation.</summary>
    public int Shown(int tile, double seconds) => Tiles.Shown(tile, seconds);

    public void Clear()
    {
        _tiles.Clear();
        Changed?.Invoke(this);
    }

    /// <summary>Texel rectangle of a sheet index.</summary>
    public Rect SourceRect(int tile) => Tiles.SourceRect(tile);

    /// <summary>Whole tile rows in a sheet <paramref name="textureHeight"/> texels high (at least one).</summary>
    public int RowsIn(int textureHeight) => Tiles.RowsIn(textureHeight);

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
            yield return new TileCell(x, y, tile.Tile) { Turn = tile.Turn };
        }
    }

    /// <summary>The tile set's file, read again when the assets changed; null without one, or when it cannot be used (logged once).</summary>
    private TileSet? Loaded()
    {
        if (_tileSet.IsNone || GameObject.Scene.TextAssets is not { } reader)
        {
            return null;
        }

        if (_loaded is { } loaded && loaded.Reader == reader && loaded.Revision == reader.Revision)
        {
            return loaded.Set;
        }

        TileSet? set = null;
        var text = "";
        try
        {
            text = reader.ReadText(_tileSet, AssetTypes.TileSet);
            set = _loaded is { Set: { } same } before && before.Text == text ? same : Engine.TileSet.Parse(text, _tileSet.ToString()); // often it was another asset that changed
        }
        catch (Exception ex) when (ex is InvalidOperationException or SerializationException)
        {
            LogSetFailed(GameObject.Scene.Logger, ex, _tileSet.ToString(), GameObject.Name);
        }

        _loaded = (reader, reader.Revision, text, set);
        return set;
    }

    [LoggerMessage(EventId = 2301, Level = LogLevel.Error, Message = "Tile set {TileSet} of '{Owner}' could not be loaded")]
    private static partial void LogSetFailed(ILogger logger, Exception exception, string tileSet, string owner);
}
