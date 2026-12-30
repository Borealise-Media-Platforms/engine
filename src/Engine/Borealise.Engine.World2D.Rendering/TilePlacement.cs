// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.World2D.Rendering;

/// <summary>Where the cells of a tilemap are drawn, and which way round. Worked out once for the map, then asked for each cell.</summary>
public readonly struct TilePlacement
{
    private readonly Tilemap _tilemap;
    private readonly TileTurn _mirrored;
    private readonly float _rotation;

    public TilePlacement(Tilemap tilemap)
    {
        ArgumentNullException.ThrowIfNull(tilemap);
        _tilemap = tilemap;
        var scale = (Vector2)tilemap.Transform.LossyScale;
        _mirrored = (scale.X < 0f ? TileTurn.FlipX : TileTurn.None) | (scale.Y < 0f ? TileTurn.FlipY : TileTurn.None);
        _rotation = tilemap.Transform.Rotation2D;
        CellSize = Vector2.Scale(tilemap.CellSize, Vector2.Abs(scale));
    }

    /// <summary>In world units.</summary>
    public Vector2 CellSize { get; }

    /// <summary>Whether cells lie as they are counted: right and up.</summary>
    public bool IsStraight => _rotation == 0f && _mirrored == TileTurn.None;

    /// <param name="source">The tile in the sheet (<see cref="TileSet.SourceRect"/>).</param>
    public void Draw(SpriteBatch batch, Texture2D texture, TileCell cell, Rect source, Color color, float depth, Material? material = null, SpritePlace place = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        var (position, size, rotation, part, flip) = At(cell, source);
        batch.Draw(texture, position, size, color, rotation, Vector2.Zero, part, flip, depth, material, place);
    }

    /// <summary>What <see cref="Draw"/> draws, about its bottom-left corner.</summary>
    internal (Vector2 Position, Vector2 Size, float Rotation, Rect Source, SpriteFlip Flip) At(TileCell cell, Rect source)
    {
        // From the cell's corner, so that neighbours share it to the last digit. One with a quarter turn to the left turns about
        // the corner to the right of it.
        var (flipX, flipY, quarter) = (cell.Turn ^ _mirrored).Look();
        var corner = _tilemap.CellToWorld(cell.X + (quarter != ((_mirrored & TileTurn.FlipX) != 0) ? 1 : 0), cell.Y + ((_mirrored & TileTurn.FlipY) != 0 ? 1 : 0));
        var flip = (flipX ? SpriteFlip.Horizontal : SpriteFlip.None) | (flipY ? SpriteFlip.Vertical : SpriteFlip.None);
        return (corner, quarter ? new Vector2(CellSize.Y, CellSize.X) : CellSize, quarter ? _rotation + 90f : _rotation, Within(source), flip);
    }

    /// <summary>
    /// A tile without the outermost sliver of its texels. Where the edge of a tile falls between two pixels, rounding may ask for
    /// the texel just outside, which is another tile of the sheet: thin lines across the map. Too little to see otherwise.
    /// </summary>
    private static Rect Within(Rect tile)
    {
        const float Sliver = 0.02f;
        return new Rect(tile.X + Sliver, tile.Y + Sliver, tile.Width - (2f * Sliver), tile.Height - (2f * Sliver));
    }
}
