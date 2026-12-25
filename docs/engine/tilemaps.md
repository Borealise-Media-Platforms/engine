# Tilemaps

## `Tilemap` (Scenes)

A sparse grid of tiles from one sprite sheet. Only painted cells are stored and drawn.

| Setting | Meaning |
|---|---|
| `Texture` | Sheet texture. Use the `point` filter for pixel art. |
| `TileWidth`, `TileHeight`, `Columns` | The sheet grid. Sheet index `n` is at column `n % Columns`, row `n / Columns` from the image's top-left, the same convention as [animation clips](animation.md). |
| `Margin`, `Spacing` | Texels before the first tile and between neighbouring tiles (default 0). Sheets with a 1 texel gap between tiles, such as Kenney's, set `Spacing` to 1. |
| `CellSize` | Cell size in local units (default 1 × 1). |
| `Color`, `SortingOrder` | Tint and draw order, on the same scale as `SpriteRenderer`. |
| `Cells` | Painted cells as `{ "x", "y", "tile" }`, saved sorted by row then column for stable diffs. |

**Placement and API:**

- Cell (0, 0) has its bottom-left corner at the GameObject's position. +x is right and +y is up, and the transform's rotation and scale apply.
- `GetTile(x, y)` returns the sheet index at a cell, or -1 for an empty cell.
- `SetTile(x, y, tile)` paints a cell; a negative `tile` clears it.
- `WorldToCell` and `CellToWorld` convert between world positions and cells. `SourceRect(tile)` gives a tile's rectangle in the sheet.
- `Changed` is raised on every edit.

**Rendering.** `SceneRenderer` draws the painted cells through the sprite batch with per-cell view culling, so the counters report tiles together with sprites. Tiles are drawn without the outermost 0.02 texel, so sheets without gaps do not bleed into each other as thin lines.

## Tiles that fit themselves: `AutoTiles`

Grass with its edges and corners is painted as one. In the Tilemap's **Auto Tiles** add an entry for it:

| Property | Meaning |
|---|---|
| `First` | sheet index of the top-left tile of its block: 3 x 3 tiles, corners outside and the middle inside, as most packs draw them |
| `Size` | 4 when the block has a fourth column and row with the pieces one tile wide |
| `InsideCorners` | the top-left one of 2 x 2 tiles for corners that go inwards, laid out as around a hole; -1 without them |
| `Middles`, `Sprinkle` | other pictures for the middle (a flower, a stone) and how many of the cells get one |

The tile palette has a button for each. Brush, Rectangle and Fill paint with it, Ctrl erases, and the edges follow. In a game:

```csharp
_map.PaintAuto(x, y, "Ground", there: false);   // dig: the walls around the hole get their edges, the collider follows
```

## Tiles that move: `Animations`

An entry says which painted `Tile` shows which `Frames` and how fast: every water tile of the map moves at once.

Maps drawn in Tiled or LDtk bring both of their own: [importing art](importing-art.md).

## `TilemapCollider2D` (Physics2D)

Collides with the `Tilemap` on the same GameObject.

- **Shapes.** The solid cells become their outline (`Outlines()`, a Box2D chain): nothing catches where one tile meets the next, on floors or on walls. Inside it a core of boxes, 0.2 of a cell smaller on each side, pushes out what got into the ground. Triggers and dynamic bodies use one box per run of cells in a row instead.
- **Ignored tiles.** `IgnoredTiles` lists sheet indices that never collide, such as decoration or background.
- **Body type.** Without a `Rigidbody2D` the body is static. A kinematic `Rigidbody2D` makes the map a moving platform.
- **Changes.** Painting at run time rebuilds the collider at the next physics step. For example, digging a hole lets bodies fall through.
- **Shared settings.** The usual collider settings (`Friction`, `Bounciness`, `IsTrigger`, `Offset`) apply to all of its boxes.

## Editing

Select a GameObject with a `Tilemap`. Its inspector shows the sheet as a tile palette:

- **Choosing the brush.** Click a tile to choose it and turn painting on, or choose **Eraser**.
- **Toggling painting.** Press **B** in the Scene view, or use the **Paint in Scene view** checkbox.
- **Painting.** Left drag paints the brush tile and Ctrl + left drag erases. A fast drag fills every cell along its path (`TilePainter.Stroke`).
- **Cursor.** The cell under the cursor is outlined.
- **Selection.** While painting, clicks do not change the selection. Turn painting off to use the gizmos again.

## Limitations

- There are no auto-tiling rules, animated tiles, or per-tile collision shapes: a solid tile collides as a full cell.
- An outline is solid from outside only. A thing put deep into the ground is pushed out by the core, not always the shortest way.
- The palette shows at most 1024 tiles.
- The palette paints one tile at a time; there are no stamps of several.
