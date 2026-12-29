# Tilemaps

## `Tilemap` (Scenes)

A sparse grid of tiles from one sprite sheet. Only painted cells are stored and drawn.

| Setting | Meaning |
|---|---|
| `TileSet` | A [tile set](#tile-sets-brlstiles) with the sheet, its grid and more; the settings from `Texture` to `Spacing` are for maps without one. |
| `Texture` | Sheet texture. Use the `point` filter for pixel art. |
| `TileWidth`, `TileHeight`, `Columns` | The sheet grid. Sheet index `n` is at column `n % Columns`, row `n / Columns` from the image's top-left, the same convention as [animation clips](animation.md). |
| `Margin`, `Spacing` | Texels before the first tile and between neighbouring tiles (default 0). Sheets with a 1 texel gap between tiles, such as Kenney's, set `Spacing` to 1. |
| `CellSize` | Cell size in local units (default 1 × 1). |
| `Color`, `SortingLayer`, `SortingOrder` | Tint and [draw order](game-2d.md#what-is-drawn-over-what), the same as for `SpriteRenderer`. On a layer sorted by Y every row of tiles stands where its bottom is (moved by `SortingOffset`), so characters walk behind walls and in front of them. |
| `Cells` | Painted cells as `{ "x", "y", "tile" }`, with a `turn` when turned, saved sorted by row then column for stable diffs. |

**Placement and API:**

- Cell (0, 0) has its bottom-left corner at the GameObject's position. +x is right and +y is up, and the transform's rotation and scale apply.
- `GetTile(x, y)` returns the sheet index at a cell, or -1 for an empty cell.
- `SetTile(x, y, tile, turn)` paints a cell; a negative `tile` clears it.
- `CellAt(point)` is the painted cell at a world position, or null; `GetCell(x, y)` has the turn too.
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

## Tile sets (`.brlstiles`)

A tile set is a file with everything about a sheet: the texture and its grid, auto tiles, animations, and for each tile what is solid
of it and its tags. Maps name it in `TileSet`, and a change in it shows in every level. A map without one uses its own settings, as
before; with one, its own texture, grid, auto tiles and animations are not looked at.

- **Make one:** **Make a tile set** in the map's palette puts the map's own settings in a file next to its sheet and gives it to the map. The tiles its collider ignores become tiles with nothing solid. Or right-click a folder: **Create > Tile Set**.
- **Edit it:** double-click the file, or **Edit** in the palette. See [the editor](../editor/editor.md#tile-set-editor).

**Shapes.** `Full` is what every tile starts as. `None` is walked through. `Bottom`, `Top`, `Left` and `Right` are halves. `SlopeUp` and
`SlopeDown` rise and fall to the right over one tile, `SlopeUpLow` + `SlopeUpHigh` and `SlopeDownHigh` + `SlopeDownLow` over two.
`CeilingUp` and `CeilingDown` hang from above. `Polygon` has its own corners, from (0, 0) at the tile's bottom left to (1, 1); with `more` in the file it has further
polygons, for a tile that is solid in several places. Maps from Tiled bring those along, and the editor changes the corners of the first.

**Tags** are words of your own: ice, ladder, lava. Capital letters do not matter.

```csharp
if (_map.HasTag((Vector2)Transform.Position, "water")) { /* the tile at this point */ }
var set = _map.Tiles;                                  // the tile set in use, or the map's own settings as one
var ice = set.HasTag(_map.GetTile(3, 0), "ice");
```

What a body touches is in [Physics2D](physics2d.md#callbacks): `Collision2D.HasTag`, `RaycastHit2D.HasTag`.

## Turned and flipped tiles

A cell can hold its tile turned by quarters and flipped, so one corner picture does for four. The collision shape turns along.

```csharp
_map.SetTile(4, 2, tile, TileTurn.Clockwise);          // also FlipX, FlipY, Half, CounterClockwise
var cell = _map.GetCell(4, 2);                         // cell.Tile, cell.Turn
```

In files a turned cell has a `turn`; the others look as they always did.

## `TilemapCollider2D` (Physics2D)

Collides with the `Tilemap` on the same GameObject.

- **Shapes.** Each tile is solid as its [tile set](#tile-sets-brlstiles) says, turned as its cell is; without one, all of it. Shapes that touch become one outline (`Outlines()`, in cells of the map; Box2D chains): nothing catches where one tile meets the next, on floors, walls or slopes. Inside full tiles a core of boxes, 0.2 of a cell smaller on each side, pushes out what got into the ground. Triggers and dynamic bodies use boxes and convex pieces instead.
- **What is there.** `ShapeAt(x, y)` is a cell's shape, `TileAt(point, normal)` the cell whose surface was touched.
- **Ignored tiles.** `IgnoredTiles` lists sheet indices that never collide on this map, whatever the tile set says.
- **Body type.** Without a `Rigidbody2D` the body is static. A kinematic `Rigidbody2D` makes the map a moving platform.
- **Changes.** Painting at run time rebuilds the collider at the next physics step. For example, digging a hole lets bodies fall through.
- **Shared settings.** The usual collider settings (`Friction`, `Bounciness`, `IsTrigger`, `Offset`) apply to all of its boxes.

## Editing

Select a GameObject with a `Tilemap`. Its inspector shows the sheet as a tile palette. Ctrl + wheel zooms it, the line under it makes it higher.

- **What to paint with.** Click a tile, or drag over several to paint them as one stamp. In the Scene view **I** takes the tile under the mouse, and Alt + drag a piece of the map with its turns.
- **Painting** is on after a click in the palette. **B** switches it.
- **Tools.** Brush, Line, Rectangle (Shift + drag with the others) and Fill. Left drag paints, Ctrl + drag erases. A stamp repeats without gaps along a line and in a rectangle. What a click would paint is shown under the mouse.
- **Turning.** **X** flips left to right, **Y** upside down, **Z** turns to the right and Shift+Z to the left: the stamp, or the piece that is selected.
- **A piece of the map.** With Select, drag a frame. Drag inside it to move it, or use the arrows; Ctrl+C, Ctrl+X, Ctrl+V and Delete do what they do everywhere, and a paste is a stamp to place with a click.
- **Undo** takes back each stroke, move, turn or paste as one step.
- **Selection.** While painting, clicks do not change the selected object. Turn painting off to use the gizmos again.

## Limitations

- An outline is solid from outside only. A thing put deep into the ground is pushed out by the core, not always the shortest way. Tiles that are solid in part have no core.
- All tiles of a map come from one sheet.
