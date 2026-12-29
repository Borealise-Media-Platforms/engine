// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine;

/// <summary>What of a tile is solid for a <c>TilemapCollider2D</c>.</summary>
public enum TileShape
{
    Full,
    None,

    /// <summary>The lower half. The other halves are called by their side too.</summary>
    Bottom,
    Top,
    Left,
    Right,

    /// <summary>Ground that rises to the right, corner to corner.</summary>
    SlopeUp,
    SlopeDown,

    /// <summary>A ceiling that rises to the right.</summary>
    CeilingUp,
    CeilingDown,

    /// <summary>A gentle slope over two tiles: up to half of the tile, and from half to the top.</summary>
    SlopeUpLow,
    SlopeUpHigh,
    SlopeDownHigh,
    SlopeDownLow,

    /// <summary>The points in <see cref="TileInfo.Points"/>.</summary>
    Polygon,
}

/// <summary>What a <see cref="TileSet"/> knows of one of its tiles.</summary>
public sealed class TileInfo
{
    private Vector2[] _points = [];
    private string[] _tags = [];
    private Vector2[][] _more = [];

    /// <summary>Sheet index.</summary>
    public int Tile { get; init; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public TileShape Shape { get; init; }

    /// <summary>The corners of a <see cref="TileShape.Polygon"/> in order, in cells: (0, 0) is the tile's bottom-left corner, (1, 1) the top-right one.</summary>
    public Vector2[] Points { get => _points; init => _points = value ?? []; }

    /// <summary>More polygons, for a tile that is solid in several places: two posts with a gap between them.</summary>
    public Vector2[][] More { get => _more; init => _more = value ?? []; }

    /// <summary>Words for the game: "ice", "ladder", "hurts".</summary>
    public string[] Tags { get => _tags; init => _tags = value ?? []; }

    /// <summary>It says nothing a tile without it does not have.</summary>
    [JsonIgnore]
    public bool IsPlain => Shape == TileShape.Full && _tags.Length == 0;

    public bool HasTag(string tag) => _tags.Contains(tag, StringComparer.OrdinalIgnoreCase);

    /// <summary>The corners of the solid part, counter-clockwise, in cells; empty when nothing of it is solid. Of several parts the first.</summary>
    public IReadOnlyList<Vector2> Outline(TileTurn turn = TileTurn.None) => Turned(Shape == TileShape.Polygon ? _points : Corners(Shape), turn);

    /// <summary>Every solid part as <see cref="Outline"/> has the first; none when nothing of it is solid.</summary>
    public IEnumerable<IReadOnlyList<Vector2>> Outlines(TileTurn turn = TileTurn.None) =>
        Shape == TileShape.None ? [] : Shape == TileShape.Polygon ? _more.Prepend(_points).Select(p => Turned(p, turn)) : [Outline(turn)];

    private static Vector2[] Turned(Vector2[] corners, TileTurn turn)
    {
        var points = corners.Select(p => turn.Apply(p)).ToArray();
        if (Area(points) < 0f)
        {
            Array.Reverse(points); // drawn the other way round, or mirrored
        }

        return points;
    }

    public bool ShouldSerializePoints() => _points.Length > 0;

    public bool ShouldSerializeMore() => _more.Length > 0;

    public bool ShouldSerializeTags() => _tags.Length > 0;

    /// <summary>Why it cannot be used; null when it can.</summary>
    [JsonIgnore]
    public string? Problem => Tile < 0 ? "'tile' is a sheet index: 0 or more."
        : Shape != TileShape.Polygon ? null
        : _more.Prepend(_points).Select(Fault).FirstOrDefault(f => f is not null);

    private static string? Fault(Vector2[]? points) => points is not { Length: >= 3 } ? "A polygon needs at least 3 points."
        : !Array.TrueForAll(points, p => p.X is >= 0f and <= 1f && p.Y is >= 0f and <= 1f) ? "The points of a polygon are inside the tile: from 0 to 1."
        : MathF.Abs(Area(points)) < 0.001f ? "The polygon has no inside."
        : Crosses(points) ? "The sides of the polygon cross each other." : null;

    /// <summary>Whether two sides of a closed line cross or touch, other than neighbours at their corner.</summary>
    public static bool Crosses(IReadOnlyList<Vector2> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        static float Side(Vector2 a, Vector2 b, Vector2 c) => ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
        static bool Within(Vector2 a, Vector2 b, Vector2 c) => c.X >= MathF.Min(a.X, b.X) && c.X <= MathF.Max(a.X, b.X) && c.Y >= MathF.Min(a.Y, b.Y) && c.Y <= MathF.Max(a.Y, b.Y);
        for (var i = 0; i < points.Count; i++)
        {
            var (a, b) = (points[i], points[(i + 1) % points.Count]);
            for (var j = i + 2; j < points.Count; j++)
            {
                if (i == 0 && j == points.Count - 1)
                {
                    continue; // neighbours, around the end of the list
                }

                var (c, d) = (points[j], points[(j + 1) % points.Count]);
                var (ac, ad, ca, cb) = (Side(a, b, c), Side(a, b, d), Side(c, d, a), Side(c, d, b));
                if ((ac * ad < 0f && ca * cb < 0f) || (ac == 0f && Within(a, b, c)) || (ad == 0f && Within(a, b, d)) || (ca == 0f && Within(c, d, a)) || (cb == 0f && Within(c, d, b)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static float Area(Vector2[] points)
    {
        var area = 0f;
        for (var i = 0; i < points.Length; i++)
        {
            var (a, b) = (points[i], points[(i + 1) % points.Length]);
            area += (a.X * b.Y) - (b.X * a.Y);
        }

        return area * 0.5f;
    }

    private static Vector2[] Corners(TileShape shape) => shape switch
    {
        TileShape.Full => [new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f)],
        TileShape.Bottom => [new(0f, 0f), new(1f, 0f), new(1f, 0.5f), new(0f, 0.5f)],
        TileShape.Top => [new(0f, 0.5f), new(1f, 0.5f), new(1f, 1f), new(0f, 1f)],
        TileShape.Left => [new(0f, 0f), new(0.5f, 0f), new(0.5f, 1f), new(0f, 1f)],
        TileShape.Right => [new(0.5f, 0f), new(1f, 0f), new(1f, 1f), new(0.5f, 1f)],
        TileShape.SlopeUp => [new(0f, 0f), new(1f, 0f), new(1f, 1f)],
        TileShape.SlopeDown => [new(0f, 0f), new(1f, 0f), new(0f, 1f)],
        TileShape.CeilingUp => [new(0f, 0f), new(1f, 1f), new(0f, 1f)],
        TileShape.CeilingDown => [new(1f, 0f), new(1f, 1f), new(0f, 1f)],
        TileShape.SlopeUpLow => [new(0f, 0f), new(1f, 0f), new(1f, 0.5f)],
        TileShape.SlopeUpHigh => [new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 0.5f)],
        TileShape.SlopeDownHigh => [new(0f, 0f), new(1f, 0f), new(1f, 0.5f), new(0f, 1f)],
        TileShape.SlopeDownLow => [new(0f, 0f), new(1f, 0f), new(0f, 0.5f)],
        _ => [],
    };
}

/// <summary>
/// A tile set (<c>.brlstiles</c>): the sheet with its grid, auto tiles, animations, and what is solid of each tile and how the game
/// calls it. Shared by the <see cref="Tilemap"/>s that name it; one without has the same from its own settings.
/// <code>
/// { "schemaVersion": 1, "texture": "asset:&lt;guid&gt;", "tileWidth": 16, "tileHeight": 16, "columns": 8,
///   "tiles": [ { "tile": 3, "shape": "slopeUp", "tags": ["grass"] } ] }
/// </code>
/// </summary>
public sealed class TileSet
{
    public const string Extension = ".brlstiles";
    public const int CurrentSchemaVersion = 1;

    private readonly SortedDictionary<int, TileInfo> _tiles = [];
    private int _tileWidth = 16;
    private int _tileHeight = 16;
    private int _columns = 1;
    private int _margin;
    private int _spacing;

    public AssetRef Texture { get; set; }

    /// <summary>Tile size in the sheet, in texels.</summary>
    public int TileWidth { get => _tileWidth; set => _tileWidth = Math.Max(1, value); }

    public int TileHeight { get => _tileHeight; set => _tileHeight = Math.Max(1, value); }

    /// <summary>Tiles per row in the sheet.</summary>
    public int Columns { get => _columns; set => _columns = Math.Max(1, value); }

    /// <summary>Texels between the sheet's top-left edge and its first tile.</summary>
    public int Margin { get => _margin; set => _margin = Math.Max(0, value); }

    /// <summary>Texels between neighbouring tiles in the sheet, across and down.</summary>
    public int Spacing { get => _spacing; set => _spacing = Math.Max(0, value); }

    public List<AutoTile> AutoTiles { get; set; } = [];

    public List<TileAnimation> Animations { get; set; } = [];

    /// <summary>The tiles there is something to say about, by sheet index. The others are full and have no tags.</summary>
    public IReadOnlyList<TileInfo> Tiles
    {
        get => [.. _tiles.Values];
        set
        {
            _tiles.Clear();
            foreach (var tile in value ?? [])
            {
                Set(tile);
            }
        }
    }

    /// <summary>Whether every tile is a full one.</summary>
    [JsonIgnore]
    public bool IsAllFull => _tiles.Values.All(t => t.Shape == TileShape.Full);

    /// <summary>What is known of a tile; one never set is full and has no tags.</summary>
    public TileInfo Info(int tile) => _tiles.GetValueOrDefault(tile) ?? new TileInfo { Tile = tile };

    /// <summary>Whether the game calls this tile so.</summary>
    public bool HasTag(int tile, string tag) => _tiles.TryGetValue(tile, out var info) && info.HasTag(tag);

    /// <summary>Says something about a tile, instead of what was said before.</summary>
    public void Set(TileInfo tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        if (tile.IsPlain)
        {
            _tiles.Remove(tile.Tile);
        }
        else
        {
            _tiles[tile.Tile] = tile;
        }
    }

    /// <summary>What a tile shows at a time: itself, or a frame of its animation.</summary>
    public int Shown(int tile, double seconds) => Animations.Count == 0 ? tile : Animations.Find(a => a.Tile == tile)?.At(seconds) ?? tile;

    /// <summary>Texel rectangle of a sheet index.</summary>
    public Rect SourceRect(int tile) =>
        new(_margin + (tile % _columns * (_tileWidth + _spacing)), _margin + (tile / _columns * (_tileHeight + _spacing)), _tileWidth, _tileHeight);

    /// <summary>Whole tile rows in a sheet <paramref name="textureHeight"/> texels high (at least one).</summary>
    public int RowsIn(int textureHeight) => Math.Max(1, (textureHeight - _margin + _spacing) / (_tileHeight + _spacing));

    /// <exception cref="SerializationException">Malformed or invalid; <see cref="SerializationException.Diagnostics"/> lists every problem.</exception>
    public static TileSet Parse(string json, string sourceName)
    {
        var diagnostics = new List<SerializationDiagnostic>();
        void Error(string path, string message) => diagnostics.Add(new SerializationDiagnostic(DiagnosticSeverity.Error, path, message));
        TileSet? set = null;
        try
        {
            var root = JObject.Parse(json);
            new JsonMigrationPipeline(CurrentSchemaVersion).Migrate(root, diagnostics);
            root.Remove("schemaVersion");
            foreach (var name in new[] { "tileWidth", "tileHeight", "columns" })
            {
                if (root[name] is { } number && !(number.Type == JTokenType.Integer && number.Value<long>() is > 0 and < 65536))
                {
                    Error(name, $"'{name}' must be a positive whole number.");
                }
            }

            foreach (var tile in root["tiles"]?.ToObject<TileInfo[]>(CreateSerializer()) ?? [])
            {
                if (tile.Problem is { } problem)
                {
                    Error($"tiles[{tile.Tile}]", problem);
                }
            }

            set = root.ToObject<TileSet>(CreateSerializer());
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            Error("", ex.Message);
        }

        return set is not null && !diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error) ? set
            : throw new SerializationException(sourceName, string.Join(" ", diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Message).DefaultIfEmpty("The tile set is empty.")), diagnostics);
    }

    public string Serialize()
    {
        var root = new JObject { ["schemaVersion"] = CurrentSchemaVersion };
        root.Merge(JObject.FromObject(this, CreateSerializer()));
        return root.ToString(Formatting.Indented);
    }

    private static JsonSerializer CreateSerializer()
    {
        var serializer = BrlsJson.CreateSerializer();
        serializer.Converters.Add(new AssetRefConverter());
        serializer.ObjectCreationHandling = ObjectCreationHandling.Replace;
        return serializer;
    }
}
