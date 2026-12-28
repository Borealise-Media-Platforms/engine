// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Build.ArtImport;

/// <summary>A picture in a map: part of an image file, maybe turned over.</summary>
/// <param name="Diagonal">Swapped along its diagonal first, as map editors store quarter turns.</param>
internal readonly record struct ArtTile(string Image, int X, int Y, int Width, int Height, bool FlipX = false, bool FlipY = false, bool Diagonal = false);

/// <summary>One tile of a layer. <paramref name="X"/> and <paramref name="Y"/> are the pixels of its top-left corner, down from the map's top.</summary>
internal readonly record struct ArtCell(int X, int Y, ArtTile Tile);

/// <summary>Something in a map with a place, in pixels down from the map's top: its middle, or the point.</summary>
internal sealed record ArtThing(string Name, string Type, Vector2 Middle, Vector2 Size, float Rotation, bool Visible, ArtTile? Tile, IReadOnlyList<Vector2> Points, IReadOnlyList<MapProperty> Properties);

/// <summary>A layer, the lowest one first in its list.</summary>
internal sealed record ArtLayer(string Name)
{
    public bool Visible { get; init; } = true;

    public Color Color { get; init; } = Color.White;

    /// <summary>In pixels, down.</summary>
    public Vector2 Offset { get; init; }

    public Vector2 Parallax { get; init; } = Vector2.One;

    public int CellWidth { get; init; }

    public int CellHeight { get; init; }

    public List<ArtCell> Cells { get; init; } = [];

    /// <summary>Cells without a picture: numbers for the game and walls.</summary>
    public List<TileCell> Numbers { get; init; } = [];

    public List<ArtThing> Things { get; init; } = [];

    public List<ArtLayer> Inside { get; init; } = [];

    public IReadOnlyList<MapProperty> Properties { get; init; } = [];

    /// <summary>Every tile of it is a wall.</summary>
    public bool Solid { get; init; }
}

/// <summary>A map as any of the map editors has it.</summary>
internal sealed record ArtMap(string Name, int Width, int Height, int CellWidth, int CellHeight, List<ArtLayer> Layers, IReadOnlyList<MapProperty> Properties)
{
    /// <summary>All tiles of the tilesets it uses, for painting on with them.</summary>
    public List<ArtSet> Sets { get; } = [];

    public HashSet<string> Notes { get; } = [];

    /// <summary>Colours that stand for nothing in pictures without transparency, by picture.</summary>
    public Dictionary<string, (byte R, byte G, byte B)> Clear { get; } = [];

    private static readonly string[] WallNames = ["solid", "wall", "collision", "collider"];

    /// <summary>Layers, tiles and values with a name like this are walls.</summary>
    public static bool IsWall(string name) => WallNames.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
}

/// <summary>A tileset: its tiles in order, and what the map editor knows about them.</summary>
internal sealed record ArtSet(string Name, int Columns, List<ArtTile> Tiles)
{
    public HashSet<ArtTile> Walls { get; } = [];

    /// <summary>What is solid of the walls that are not solid all over; the number of the tile is not theirs yet.</summary>
    public Dictionary<ArtTile, TileInfo> Shapes { get; } = [];

    public Dictionary<ArtTile, (List<ArtTile> Frames, float FramesPerSecond)> Animations { get; } = [];
}
