// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Build.ArtImport;

/// <summary>
/// Makes a prefab of a map: a tilemap for every layer, walls where the map has them, and an object for every thing in it. The tiles of all
/// tilesets go into one sheet, so the map can be painted on in the editor.
/// </summary>
/// <param name="prefabs">Prefabs of the project by name: a thing whose type is called like one becomes a copy of it.</param>
internal sealed partial class MapWriter(ArtMap map, Func<string, Image> images, IReadOnlyDictionary<string, (Guid Id, string Json)> prefabs, SceneSerializer serializer)
{
    private const int MaxSheet = 8192, MaxSprites = 5000;

    private readonly Dictionary<(int Width, int Height), TileSheet> _sheets = [];
    private readonly Dictionary<(int Width, int Height), TileSet> _sets = [];
    private readonly Dictionary<ArtTile, Rect> _parts = [];
    private IReadOnlyDictionary<(int Width, int Height), AssetRef> _files = new Dictionary<(int, int), AssetRef>();
    private readonly Scene _scene = new("map");
    private int _order;
    private int _sprites;

    /// <summary>The tiles of one size, in rows.</summary>
    private sealed class TileSheet(int columns)
    {
        public int Columns { get; } = columns;

        public Dictionary<ArtTile, int> Index { get; } = [];

        public List<ArtTile> Tiles { get; } = [];

        public void Add(ArtTile tile)
        {
            if (Index.TryAdd(tile, Tiles.Count))
            {
                Tiles.Add(tile);
            }
        }
    }

    /// <summary>A sheet for each size of tiles the map has.</summary>
    public IReadOnlyDictionary<(int Width, int Height), Image> Sheets { get; private set; } = new Dictionary<(int, int), Image>();

    /// <summary>The pictures that are no tiles: big trees, backgrounds.</summary>
    public Image? Parts { get; private set; }

    /// <summary>Lays out the two pictures; their ids are needed for <see cref="Prefab"/>.</summary>
    public void Draw()
    {
        var cells = Cells(map.Layers).ToList();
        foreach (var size in cells.Where(IsCell).GroupBy(c => (c.Layer.CellWidth, c.Layer.CellHeight)))
        {
            var sets = map.Sets.Where(s => s.Tiles.Exists(t => (t.Width, t.Height) == size.Key)).ToList();
            var sheet = _sheets[size.Key] = new TileSheet(Math.Max(1, sets.Select(s => s.Columns).DefaultIfEmpty(16).Max()));
            foreach (var set in sets)
            {
                foreach (var tile in set.Tiles.Where(t => (t.Width, t.Height) == size.Key))
                {
                    sheet.Add(tile);
                }

                while (sheet.Tiles.Count % sheet.Columns != 0)
                {
                    sheet.Tiles.Add(default); // the next tileset starts a row: its blocks stay blocks
                }
            }

            foreach (var (_, cell) in size)
            {
                sheet.Add(Straight(cell.Tile)); // the cell keeps its turn
            }
        }

        Sheets = _sheets.ToDictionary(s => s.Key, s =>
        {
            var ((width, height), sheet) = s;
            var image = Blank(sheet.Columns * width, (sheet.Tiles.Count + sheet.Columns - 1) / sheet.Columns * height);
            for (var i = 0; i < sheet.Tiles.Count; i++)
            {
                Copy(sheet.Tiles[i], image, i % sheet.Columns * width, i / sheet.Columns * height);
            }

            return image;
        });

        // The rest in rows, the tallest first, a pixel apart.
        var parts = cells.Where(c => !IsCell(c)).Select(c => c.Cell.Tile).Concat(Things(map.Layers).Select(t => t.Tile).OfType<ArtTile>()).Where(t => t.Width > 0 && t.Height > 0).Distinct().OrderByDescending(High).ThenByDescending(Wide).ToList();
        if (parts.Count == 0)
        {
            return;
        }

        var width = Math.Max(parts.Max(Wide), (int)Math.Ceiling(Math.Sqrt(parts.Sum(p => (double)(Wide(p) + 1) * (High(p) + 1)))));
        var (x, y, row) = (0, 0, 0);
        foreach (var part in parts)
        {
            if (x > 0 && x + Wide(part) > width)
            {
                (x, y, row) = (0, y + row + 1, 0);
            }

            _parts[part] = new Rect(x, y, Wide(part), High(part));
            (x, row) = (x + Wide(part) + 1, Math.Max(row, High(part)));
        }

        Parts = Blank(width, y + row);
        foreach (var (part, at) in _parts)
        {
            Copy(part, Parts, (int)at.X, (int)at.Y);
        }
    }

    /// <summary>
    /// The tile set of a sheet, when Tiled gave tiles a shape or there is one already. What was added to that one in the editor stays: tags,
    /// auto tiles, and the shapes of tiles that have none in Tiled.
    /// </summary>
    public TileSet? Tiles((int Width, int Height) size, AssetRef picture, TileSet? there)
    {
        var sheet = _sheets[size];
        var shapes = map.Sets.SelectMany(s => s.Shapes).Where(s => sheet.Index.ContainsKey(s.Key)).ToList();
        if (shapes.Count == 0 && there is null)
        {
            return null;
        }

        var set = there ?? new TileSet();
        (set.Texture, set.TileWidth, set.TileHeight, set.Columns, set.Margin, set.Spacing) = (picture, size.Width, size.Height, sheet.Columns, 0, 0);
        var moving = Moving(sheet).ToList();
        set.Animations = [.. moving, .. set.Animations.Where(a => !moving.Exists(m => m.Tile == a.Tile))];
        foreach (var (tile, shape) in shapes)
        {
            var at = sheet.Index[tile];
            set.Set(new TileInfo { Tile = at, Shape = shape.Shape, Points = shape.Points, More = shape.More, Tags = set.Info(at).Tags });
        }

        return _sets[size] = set;
    }

    private IEnumerable<TileAnimation> Moving(TileSheet sheet) => map.Sets.SelectMany(s => s.Animations)
        .Where(a => a.Value.Frames.Count > 0 && a.Value.Frames.TrueForAll(sheet.Index.ContainsKey) && sheet.Index.ContainsKey(a.Key))
        .Select(a => new TileAnimation { Tile = sheet.Index[a.Key], FramesPerSecond = a.Value.FramesPerSecond, Frames = [.. a.Value.Frames.Select(f => sheet.Index[f])] });

    /// <param name="tileSets">The files of what <see cref="Tiles"/> gave.</param>
    public string Prefab(IReadOnlyDictionary<(int Width, int Height), AssetRef> sheets, IReadOnlyDictionary<(int Width, int Height), AssetRef> tileSets, AssetRef parts)
    {
        _files = tileSets;
        var root = _scene.CreateGameObject(map.Name);
        var about = root.AddComponent<MapObject>();
        (about.Type, about.Size, about.Properties) = ("Map", new Vector2(map.Width, map.Height), [.. map.Properties]);
        foreach (var layer in map.Layers)
        {
            Write(layer, root, sheets, parts);
        }

        if (_sprites > MaxSprites)
        {
            map.Notes.Add($"{_sprites} pictures of the map are not tiles of its cell size, so each is an object of its own. That is a lot: draw such layers with tiles as big as the map's cells.");
        }

        return Steady(serializer.SerializePrefab(root));
    }

    private void Write(ArtLayer layer, GameObject parent, IReadOnlyDictionary<(int Width, int Height), AssetRef> sheets, AssetRef parts)
    {
        var node = Child(layer.Name, parent);
        node.Transform.LocalPosition = new Vector3(layer.Offset.X / map.CellWidth, -layer.Offset.Y / map.CellHeight, 0f);
        node.SetActive(layer.Visible);
        if (layer.Parallax != Vector2.One)
        {
            node.AddComponent<Parallax2D>().Distance = Vector2.One - layer.Parallax;
        }

        if (layer.Properties.Count > 0)
        {
            node.AddComponent<MapObject>().Properties = [.. layer.Properties];
        }

        // A cell takes one tile of a tilemap. LDtk may stack several: the next ones go on tilemaps above.
        var levels = new List<List<TileCell>>();
        var taken = new Dictionary<(int, int), int>();
        foreach (var item in layer.Cells)
        {
            var (px, py, tile) = item;
            if (!IsCell((layer, item)))
            {
                Sprite(node, "tile", new Vector2(px + (Wide(tile) / 2f), py + (High(tile) / 2f)), new Vector2(Wide(tile), High(tile)), tile, layer.Color, parts, _order);
                continue;
            }

            var cell = (px / layer.CellWidth, Bottom(layer, py) / layer.CellHeight);
            var level = taken[cell] = taken.GetValueOrDefault(cell, -1) + 1;
            if (level == levels.Count)
            {
                levels.Add([]);
            }

            levels[level].Add(new TileCell(cell.Item1, cell.Item2, _sheets[(layer.CellWidth, layer.CellHeight)].Index[Straight(tile)]) { Turn = Turn(tile) });
        }

        for (var i = 0; i < levels.Count; i++)
        {
            var tilemap = Tilemap(i == 0 ? node : Child($"{layer.Name} {i + 1}", node), layer, levels[i], sheets[(layer.CellWidth, layer.CellHeight)]);
            Walls(tilemap, layer.Solid);
        }

        if (layer.Numbers.Count > 0)
        {
            Walls(Tilemap(node, layer, layer.Numbers, AssetRef.None), layer.Solid);
        }

        _order++;
        foreach (var thing in layer.Things)
        {
            Thing(thing, node, layer, parts);
        }

        _order++;
        foreach (var inside in layer.Inside)
        {
            Write(inside, node, sheets, parts);
        }
    }

    private Tilemap Tilemap(GameObject on, ArtLayer layer, List<TileCell> cells, AssetRef picture)
    {
        var tilemap = on.AddComponent<Tilemap>();
        var sheet = picture.IsNone ? new TileSheet(1) : _sheets[(layer.CellWidth, layer.CellHeight)];
        (tilemap.Texture, tilemap.TileWidth, tilemap.TileHeight, tilemap.Columns) = (picture, layer.CellWidth, layer.CellHeight, sheet.Columns);
        (tilemap.CellSize, tilemap.Color, tilemap.SortingOrder) = (new Vector2((float)layer.CellWidth / map.CellWidth, (float)layer.CellHeight / map.CellHeight), layer.Color, _order);
        tilemap.Cells = cells;
        var shown = cells.Select(c => c.Tile).ToHashSet();
        tilemap.Animations = [.. Moving(sheet).Where(a => shown.Contains(a.Tile))];
        if (!picture.IsNone && _files.TryGetValue((layer.CellWidth, layer.CellHeight), out var file))
        {
            tilemap.TileSet = file;
        }

        return tilemap;
    }

    private void Walls(Tilemap tilemap, bool all)
    {
        var walls = map.Sets.SelectMany(s => s.Walls).ToHashSet();
        var sheet = tilemap.Texture.IsNone ? null : _sheets[(tilemap.TileWidth, tilemap.TileHeight)];
        var open = all ? [] : tilemap.Cells.Select(c => c.Tile).Distinct().Where(t => sheet is null || !(walls.Contains(sheet.Tiles[t]) || HasShape(t))).ToList();
        bool HasShape(int tile) => _sets.TryGetValue((tilemap.TileWidth, tilemap.TileHeight), out var set) && set.Info(tile).Shape is not (TileShape.Full or TileShape.None);
        if (all || open.Count < tilemap.Cells.Select(c => c.Tile).Distinct().Count())
        {
            tilemap.GameObject.AddComponent<TilemapCollider2D>().IgnoredTiles = open;
        }
    }

    private void Thing(ArtThing thing, GameObject parent, ArtLayer layer, AssetRef parts)
    {
        GameObject node;
        if (thing.Type.Length > 0 && prefabs.TryGetValue(thing.Type, out var prefab))
        {
            node = serializer.InstantiatePrefab(prefab.Json, _scene, parent.Transform, thing.Type).Root;
            (node.Prefab, node.Name) = (new AssetRef(prefab.Id), thing.Name.Length > 0 ? thing.Name : thing.Type);
            node.Transform.LocalPosition = At(thing.Middle);
        }
        else if (thing.Tile is { Width: > 0, Height: > 0 } look)
        {
            node = Sprite(parent, thing.Name.Length > 0 ? thing.Name : thing.Type.Length > 0 ? thing.Type : "picture", thing.Middle, thing.Size, look, layer.Color, parts, _order);
        }
        else
        {
            node = Child(thing.Name.Length > 0 ? thing.Name : thing.Type.Length > 0 ? thing.Type : "object", parent);
            node.Transform.LocalPosition = At(thing.Middle);
        }

        if (thing.Rotation != 0f)
        {
            node.Transform.LocalRotation = Quaternion.Euler(0f, 0f, thing.Rotation);
        }

        node.SetActive(thing.Visible && node.ActiveSelf);
        if (node.GetComponent<MapObject>() is null)
        {
            var about = node.AddComponent<MapObject>();
            (about.Type, about.Size, about.Properties) = (thing.Type, Units(thing.Size), [.. thing.Properties]);
            about.Points = [.. thing.Points.Select(p => new Vector2(p.X / map.CellWidth, -p.Y / map.CellHeight))];
        }

        if (thing.Tile is null && ArtMap.IsWall(thing.Type.Length > 0 ? thing.Type : layer.Name) && thing.Size.X > 0 && thing.Size.Y > 0 && node.GetComponent<Collider2D>() is null)
        {
            node.AddComponent<BoxCollider2D>().Size = Units(thing.Size);
        }
    }

    private GameObject Sprite(GameObject parent, string name, Vector2 middle, Vector2 size, ArtTile look, Color color, AssetRef parts, int order)
    {
        _sprites++;
        var node = Child(name, parent);
        node.Transform.LocalPosition = At(middle);
        var sprite = node.AddComponent<SpriteRenderer>();
        (sprite.Texture, sprite.SourceRect, sprite.Size, sprite.Color, sprite.SortingOrder) = (parts, _parts[look], Units(size), color, order);
        return node;
    }

    private GameObject Child(string name, GameObject parent)
    {
        var node = _scene.CreateGameObject(name);
        node.Transform.SetParent(parent.Transform, worldPositionStays: false);
        return node;
    }

    private Vector3 At(Vector2 pixels) => new(pixels.X / map.CellWidth, map.Height - (pixels.Y / map.CellHeight), 0f);

    private Vector2 Units(Vector2 pixels) => new(pixels.X / map.CellWidth, pixels.Y / map.CellHeight);

    /// <summary>The same map gives the same file: the ids of its objects come from its name and their place in it.</summary>
    private string Steady(string json)
    {
        var text = new StringBuilder(json);
        foreach (var (number, id) in ObjectId().Matches(json).Select(m => m.Groups[1].Value).Distinct().Index())
        {
            text.Replace(id, new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{map.Name}/{number}")).AsSpan(0, 16)).ToString());
        }

        return text.ToString();
    }

    [GeneratedRegex("\"id\": \"([0-9a-f-]{36})\"")]
    private static partial Regex ObjectId();

    /// <summary>Whether a tile fills a cell of its layer: what is bigger, or stands between cells, becomes a sprite.</summary>
    private bool IsCell((ArtLayer Layer, ArtCell Cell) at) => (at.Cell.Tile.Width, at.Cell.Tile.Height) == (at.Layer.CellWidth, at.Layer.CellHeight)
        && (!at.Cell.Tile.Diagonal || at.Layer.CellWidth == at.Layer.CellHeight) && at.Cell.X % at.Layer.CellWidth == 0 && Bottom(at.Layer, at.Cell.Y) % at.Layer.CellHeight == 0;

    private int Bottom(ArtLayer layer, int y) => (map.Height * map.CellHeight) - y - layer.CellHeight;

    private static ArtTile Straight(ArtTile tile) => tile with { FlipX = false, FlipY = false, Diagonal = false };

    private static TileTurn Turn(ArtTile tile) => (tile.FlipX ? TileTurn.FlipX : 0) | (tile.FlipY ? TileTurn.FlipY : 0) | (tile.Diagonal ? TileTurn.Swap : 0);

    private static int Wide(ArtTile tile) => tile.Diagonal ? tile.Height : tile.Width;

    private static int High(ArtTile tile) => tile.Diagonal ? tile.Width : tile.Height;

    private static IEnumerable<(ArtLayer Layer, ArtCell Cell)> Cells(IEnumerable<ArtLayer> layers) => layers.SelectMany(l => l.Cells.Select(c => (l, c)).Concat(Cells(l.Inside)));

    private static IEnumerable<ArtThing> Things(IEnumerable<ArtLayer> layers) => layers.SelectMany(l => l.Things.Concat(Things(l.Inside)));

    private static Image Blank(int width, int height) => width <= MaxSheet && height <= MaxSheet
        ? new Image(width, height, new byte[width * height * 4]) : throw new ArtImportException($"The map's pictures make a sheet of {width} x {height} pixels; at most {MaxSheet} each way work on every computer.");

    private void Copy(ArtTile tile, Image to, int left, int top)
    {
        if (tile.Image is null)
        {
            return;
        }

        var from = images(tile.Image);
        (byte R, byte G, byte B)? clear = map.Clear.TryGetValue(tile.Image, out var color) ? color : null;
        for (var y = 0; y < High(tile); y++)
        {
            for (var x = 0; x < Wide(tile); x++)
            {
                var (sx, sy) = (tile.FlipX ? Wide(tile) - 1 - x : x, tile.FlipY ? High(tile) - 1 - y : y);
                (sx, sy) = tile.Diagonal ? (sy, sx) : (sx, sy);
                (sx, sy) = (sx + tile.X, sy + tile.Y);
                if (sx >= 0 && sy >= 0 && sx < from.Width && sy < from.Height
                    && from.Pixels.AsSpan(((sy * from.Width) + sx) * 4, 4) is var pixel && !(clear is { } nothing && (pixel[0], pixel[1], pixel[2]) == nothing))
                {
                    pixel.CopyTo(to.Pixels.AsSpan((((top + y) * to.Width) + left + x) * 4));
                }
            }
        }
    }
}
