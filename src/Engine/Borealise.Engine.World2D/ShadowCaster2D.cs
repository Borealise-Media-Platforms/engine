// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>Something with a solid shape of its own, which a shadow can take: colliders.</summary>
public interface IOutlined2D
{
    /// <summary>Closed lines in the object's own space, the solid side on the left.</summary>
    IEnumerable<IReadOnlyList<Vector2>> Outlines2D();

    /// <summary>On a tilemap: the tiles that are not solid whatever their tile set says.</summary>
    IReadOnlyList<int> LeftOutTiles => [];
}

public enum ShadowShape2D
{
    /// <summary>The tiles of a tilemap, else the colliders, else the picture's rectangle: the first the object has.</summary>
    Auto,

    /// <summary>The colliders on the object.</summary>
    Collider,

    /// <summary>The solid parts of the tilemap's tiles, as its tile set has them.</summary>
    Tiles,

    /// <summary>The rectangle of the sprite.</summary>
    Sprite,

    /// <summary><see cref="ShadowCaster2D.Points"/>.</summary>
    Own,
}

/// <summary>Stands in the way of the light of <see cref="Light2D"/>s with shadows.</summary>
[ComponentId("Borealise.Engine.ShadowCaster2D")]
public sealed class ShadowCaster2D : Component
{
    private float _lightInside = 1f;
    private Vector2[] _points = [new(-0.5f, -0.5f), new(0.5f, -0.5f), new(0.5f, 0.5f), new(-0.5f, 0.5f)];
    private TileCache? _tiles;

    [SerializeField]
    public ShadowShape2D Shape { get; set; }

    /// <summary>
    /// How deep light gets into it before the shadow begins, in world units. A crate is then lit itself, and a wall at its edge; at 0 all
    /// of it is in its own shadow.
    /// </summary>
    [SerializeField]
    public float LightInside { get => _lightInside; set => _lightInside = Math.Max(0f, value); }

    /// <summary>The corners of an <see cref="ShadowShape2D.Own"/> shape, one after the other, in local units.</summary>
    [SerializeField]
    [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
    public Vector2[] Points { get => _points; set => _points = value ?? []; }

    /// <summary>What <see cref="Shape"/> comes to on this object.</summary>
    public ShadowShape2D Resolved => Shape != ShadowShape2D.Auto ? Shape
        : GameObject.GetComponent<Tilemap>() is not null ? ShadowShape2D.Tiles
        : GameObject.GetComponents<Component>().Any(c => c is IOutlined2D && c.Enabled) ? ShadowShape2D.Collider
        : ShadowShape2D.Sprite;

    /// <summary>The closed lines it casts shadows from, in local units, the solid side on the left. The same list as long as nothing changed.</summary>
    public IReadOnlyList<IReadOnlyList<Vector2>> Outlines()
    {
        switch (Resolved)
        {
            case ShadowShape2D.Tiles when GameObject.GetComponent<Tilemap>() is { } map:
                var leftOut = GameObject.GetComponents<Component>().OfType<IOutlined2D>().FirstOrDefault()?.LeftOutTiles ?? [];
                return (_tiles is { } cache && cache.Map == map ? cache : _tiles = new TileCache(map)).Outlines(leftOut);
            case ShadowShape2D.Collider:
                return [.. GameObject.GetComponents<Component>().Where(c => c.Enabled).OfType<IOutlined2D>().SelectMany(c => c.Outlines2D())];
            case ShadowShape2D.Sprite when GameObject.GetComponent<SpriteRenderer>() is { } sprite:
                var low = new Vector2(-sprite.Pivot.X * sprite.Size.X, -sprite.Pivot.Y * sprite.Size.Y);
                var high = low + sprite.Size;
                return [[low, new Vector2(high.X, low.Y), high, new Vector2(low.X, high.Y)]];
            case ShadowShape2D.Own when _points.Length > 2:
                return [Area(_points) < 0f ? [.. _points.Reverse()] : _points];
            default:
                return [];
        }
    }

    private static float Area(Vector2[] points)
    {
        var area = 0f;
        for (var i = 0; i < points.Length; i++)
        {
            var (a, b) = (points[i], points[(i + 1) % points.Length]);
            area += (a.X * b.Y) - (b.X * a.Y);
        }

        return area;
    }

    /// <summary>The outlines of a map, worked out again only after it was painted.</summary>
    private sealed class TileCache
    {
        private IReadOnlyList<IReadOnlyList<Vector2>>? _outlines;
        private TileSet? _set;
        private Vector2 _cell;
        private int[] _leftOut = [];

        public TileCache(Tilemap map)
        {
            Map = map;
            map.Changed += _ => _outlines = null;
        }

        public Tilemap Map { get; }

        public IReadOnlyList<IReadOnlyList<Vector2>> Outlines(IReadOnlyList<int> leftOut)
        {
            var set = Map.Tiles;
            if (_outlines is not null && ReferenceEquals(set, _set) && _cell == Map.CellSize && leftOut.SequenceEqual(_leftOut))
            {
                return _outlines;
            }

            (_set, _cell, _leftOut) = (set, Map.CellSize, [.. leftOut]);
            var without = _leftOut.ToHashSet();
            return _outlines =
            [
                .. TileOutlines.Around(Map.EnumerateTiles().Where(c => !without.Contains(c.Tile)).SelectMany(c => set.Info(c.Tile).Outlines(c.Turn).Select(o => (c.X, c.Y, o))).Where(c => c.Item3.Count > 2))
                    .Select(loop => (IReadOnlyList<Vector2>)[.. loop.Select(p => Vector2.Scale(p, _cell))]),
            ];
        }
    }
}
