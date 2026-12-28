# Importing art: Aseprite, Tiled, LDtk

Save the file of your drawing program or map editor in the project's `Assets` folder. The editor turns it into assets next to it, and does
so again whenever you save the file: draw, save, look at the game. Without the editor: `brls import <project>`.

Importing again writes the same files with the same ids. Sprites, animations and copies of a map in your scenes stay connected and get the
changes. So change a map where you drew it, and put what is only yours in the scene next to it.

## Aseprite (`.aseprite`, `.ase`)

`hero.aseprite` becomes `hero.png`, a sheet of all frames, and an animation for each tag: `hero-walk.brlsanim`, `hero-jump.brlsanim`.
A file with frames but no tags becomes one animation, `hero.brlsanim`. Play them with a `SpriteAnimator`.

- Frames that stay longer do so in the game. Tags may go backwards or there and back; one with a number of repeats plays that often and stops.
- Importing again takes the frames, times and tags from the drawing and keeps the events and pivots you gave the animation in the editor.
- Hidden layers, reference layers and what is in hidden groups stay out.
- Blend modes other than Normal and tilemap layers are not known here: the console says so. Merge the layer down, or convert it.

## Tiled (`.tmx`)

`level.tmx` becomes the prefab `level.brlsprefab`: drag it into a scene. One cell is one unit, the map's bottom left is at the object.

| In Tiled | In the game |
|---|---|
| tile layer | a `Tilemap`, with the tiles of all tilesets in one sheet, so you can paint on |
| turned and flipped tiles, animated tiles | as in Tiled; a turned cell keeps its [turn](tilemaps.md#turned-and-flipped-tiles), so it can be picked and painted on |
| tiles bigger than a cell (trees) | sprites standing on their cell |
| object | an object with its name, and a `MapObject` with its type, size and properties |
| object whose type is the name of a prefab of your project | a copy of that prefab, in its place |
| group, image layer, opacity, tint, offset, parallax | the same |

Walls: a layer with the property `solid`, tiles with that property or with a shape in Tiled's collision editor, and everything called
*wall*, *solid* or *collision*: a layer, a tile's type, a rectangle. 
Shapes from the collision editor come along in a [tile set](tilemaps.md#tile-sets-brlstiles) next to the map, `level-tiles.brlstiles`:
rectangles, polygons and ellipses, turned ones too. A tile has one shape, so of several the largest is taken, and the console says so. Other
tiles collide as whole cells. Tags, auto tiles and shapes of other tiles that you add to that file stay when the map is imported again.

Maps have to have square or rectangular cells (no isometric or hexagonal ones). Layers may be stored as CSV, or Base64 plain, zlib or gzip.
Objects made from templates have to be detached to keep what the template says.

## LDtk (`.ldtk`)

Every level becomes a prefab: `world-Level_0.brlsprefab`. Tile and auto layers are as above, and tiles stacked in one cell go on tilemaps
above each other. Entities become objects as Tiled's do, with their fields as properties, or copies of the prefab of that name.

Each value of an IntGrid layer is a tilemap without a picture, called as the value is. It collides when its name says *wall*, *solid* or
*collision*; ask any other for its cells, for water or ladders. The level's own fields, `worldX` and `worldY` are on the prefab's `MapObject`.

## In code

```csharp
foreach (var door in GameObject.Scene.FindObjectsOfType<MapObject>().Where(o => o.Type == "Door"))
{
    var leads = door.Text("leadsTo");          // null when it is not there
    var price = door.Number("price", 0);
    var locked = door.Is("locked");
}
```

`Size` is in units, `Points` are the corners of polygons and paths from the object's place: a route for a guard, drawn in the map.
