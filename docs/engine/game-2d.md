# Ready parts for 2D games

What nearly every 2D game needs, as components to add in the editor (**Add Component**) and to use from code.

## The camera: `CameraFollow2D`

Put it on the object with the `Camera` and set **Target**.

| | |
|---|---|
| **Sharpness** | how quickly it catches up; 0 sticks to the target |
| **Min**, **Max** | the level's lower left and upper right corner: the view never shows more. Both the same: no limits |
| **Dead Zone** | how far the target moves from the middle before the camera goes along |
| **Look Ahead** | shows more of where the target goes |
| **Others** | more players: the camera shows them all, and goes further away when they part |
| **Follow** | 1 follows, 0.1 only leans towards the target: an arena that fits the screen |

`CameraFollow2D.Shake(0.5f)` shakes the view, `Snap()` jumps to the target after a teleport. A **`CameraZone2D`** gives a part of the level a view of
its own: a boss room the camera does not leave, with **View Size** nearer or further away.

**`Parallax2D`** makes a layer move less than the level: **Distance** 1 is the sky, 0 the level itself, below 0 in front of it. **Drift** lets
clouds go by themselves. With **Repeats After** (the width of one picture) three pictures side by side never end.

## Exact pixels

Pixel art flickers and gets pixels of different sizes when the screen does not fit it. Set **Pixels Per Unit** on the camera to how many pixels of the art make one unit (16 for tiles of 16
pixels in cells of 1). Each of them is then a whole number of screen pixels, and the camera moves by whole screen pixels. The view gets a little larger or smaller than **Orthographic Size**
says, as near as it can. Give the pictures the `point` filter.

## Several cameras, split screen and a map

Every enabled `Camera` draws, the lower **Order** first. `Scene.MainCamera` is the one that fills the screen.

| | |
|---|---|
| **Viewport** | its part of the screen, 0 to 1 from the bottom-left corner: `0, 0, 0.5, 1` is the left half |
| **See Through** | draws over the cameras under it, without a background |
| **Only Layers**, **Hidden Layers** | what it shows or leaves out, by the names in **`ViewLayer`** components, which count for everything under their object |
| **Picture** | draws into a **camera picture** and not on the screen |
| **Pictures Per Second** | how often that is; 0 is every frame. 10 is enough for a map |

Of cameras that fill the screen only the highest is drawn; with the same Order the first one. `camera.Sees(Input.MousePosition)` says whose part the mouse is on, and
`ScreenToWorld` counts from there.

A **camera picture** (`.brlsview`, **Create > Camera Picture** in the Project panel) has a size and goes wherever a texture does: on a sprite, an image of the interface, a
material. A monitor, a mirror, a map in a frame.

**`Minimap2D`** on a camera makes it the camera of a map (**Create Minimap Camera** in the Hierarchy puts one in the corner): it goes with **Target**, turns with it if you like, and shows the level
without its lights. The camera's Orthographic Size is how much is on the map. **`MinimapMarker2D`** on an object is its sign there, equally large however much the map shows: a picture or a square, a
color, **Turns** with the object, **Keep On Map** stays at the edge when the object is far away. Other cameras do not show markers.

Each camera costs another drawing of what it sees.

## Movement: tweens

```csharp
door.Transform.MoveTo(open, 0.5f);
coin.Transform.ScaleTo(1.3f, 0.1f).Loop(2);            // larger, and back
sprite.FadeTo(0f, 0.4f).Then(() => GameObject.Destroy());
enemySprite.Flash(Color.Red);
```

`MoveTo`, `MoveBy`, `ScaleTo`, `TurnBy`, `Shake`, `ColorTo`, `FadeTo`, `Flash`, and `GameObject.Change("fuel", 1f, t => ...)` for anything else. The
last argument is the `Ease`: `Out` (the default), `In`, `InOut`, `Linear`, `Back`, `Bounce`, `Elastic`. `After(seconds)` waits, `Loop()` repeats,
`WhilePaused()` goes on while the game is paused, `Stop()` ends it.

One after the other is `await`:

```csharp
public async void Open()
{
    await Transform.MoveBy(new Vector2(0, 3), 0.8f, Ease.InOut);
    await lamp.GetComponent<SpriteRenderer>()!.FadeTo(1f, 0.3f);
    Say("Come in.");
}
```

A tween belongs to its object and ends with it; code that waits for it ends there too. Code that waits for a tween
that is stopped goes on. A new movement of an object takes over from the one before.

Waiting for time or for something to happen is `Wait` ([waiting](csharp-scripting.md#waiting)).

Without code: **`TweenMotion`** moves, turns and scales its object for ever. A coin that floats, a saw, a title that breathes.

## Somebody who walks: `Walker2D`

Add **`Walker2D`** to an object with a picture, press Play, and it walks: no script. It brings a `CharacterController2D` and a `CapsuleCollider2D` along;
fit the capsule to the picture in the Scene view. **View** says from where it is looked at:

| View | |
|---|---|
| **Side** | walks left and right, falls, jumps, climbs ladders |
| **Top** | walks every way, no faster on a diagonal; the settings for jumping are not shown |

It listens to the project's actions `move` (a vector), `jump` and `run`; other names go into **Move Action** and the two after it. A project without them
has W A S D, the arrows and the left stick, Space and A, Shift and X. For a phone give the actions touch controls ([input](input.md)).

**Jump Height** is in units, and the Scene view draws the way of a jump under the selected character: walking, and paler, running. What a
platform is to be reached by is seen before Play.

| | |
|---|---|
| **Short Jump** | how high it still goes when the button is let go at once |
| **Jumps** | 2 for a double jump |
| **Coyote Time**, **Jump Buffer** | a jump a moment after an edge, or before landing, still counts |
| **Gravity**, **Fall Gravity**, **Max Fall Speed** | its own, on the way up and down; the scene's gravity does not reach it |
| **Wall Jumps** | slides down walls it is pressed against, and jumps off them |

Down and jump together let it fall through a platform with **One Way**. A platform that moves carries it, and a jump keeps the platform's speed.

**`Ladder2D`** goes on an object with a box collider as high as the ladder. Up or down takes hold, a jump or walking off the side lets go. At its top
put a ledge, or a **One Way** platform just as high.

Its picture turns to where it walks (**Turns Picture**; it has to look right). A state graph on it or right under it gets `Speed` and `Grounded`, as in 3D.

```csharp
var walker = GetComponent<Walker2D>()!;
walker.Landed += speed => { if (speed > 15f) Dust(); };
walker.Throw(new Vector2(0f, 18f)); // a spring
walker.UsesControls = false;        // a script says where: an enemy, a cutscene
walker.Direction = Vector2.UnitX;
walker.Jump();
```

For another way of moving write your own with [`CharacterController2D`](physics2d.md#characters-moved-by-code).

## Finding the way: `Agent2D`

For levels seen from above. It walks around every tilemap that has a `TilemapCollider2D` and around box and circle colliders: pillars, crates, shut
doors. A door that opens is a way at its next look, twice a second. It walks with its `Walker2D` (**View** Top) or its `Rigidbody2D` when it has one. Other agents and triggers are not in its way.

| Task | |
|---|---|
| **Chase** | after the target while it is within **Sight** (with **Needs To See**, only when no wall and no shut door is between them; a crate that can be pushed hides nobody) |
| **Flee** | away from it |
| **Patrol** | from one of its **Points** (empty objects) to the next |
| **Guard** | patrols, goes after the target when it notices it, and back when it has lost it |
| **Wander** | strolls around where it started |
| **Wait** | until code says `GoTo(place)`; false when there is no way |

`Direction` and `IsMoving` are for its picture, `Noticed` for an exclamation mark, `Arrived` for what comes next. Games on a grid ask `TilePath.Find`
themselves: for a path to show before a move, or how far something is.

It does not jump: for a level seen from the side, let enemies walk to and fro.

## Physics

- **`HingeJoint2D`**: a door, a wheel, a seesaw, a chain. **Use Limits** stops it at two angles, **Motor Torque** drives it.
- **`RopeJoint2D`**: at most so far apart, slack below. Turn it off to cut it.
- **`SpringJoint2D`**: pulls to a distance and swings.

Each goes on an object with a `Rigidbody2D`, tied to **Connected Body** or, without one, to its place in the world.
The angle 0 of a hinge and the length of a rope without one are as things stand at the start; turning the joint off and on, or a new anchor, measures them again.

**`MovingPlatform2D`** takes a kinematic body to **Travel** and back.

## Doors, buttons and things to pick up

A door without a line of code: draw its parts, group them (Ctrl+G), and add **`Door2D`** to the group. It **slides** or **turns** between shut, where
it stands in the scene, and open, and its colliders go along. **Close After** shuts it by itself. It does not look whether somebody stands in the way.

**`Trigger2D`** is what opens it: a button, a pressure plate, or a place in front of the door. It goes on an object with a collider that has
**Is Trigger**, with the door's group in **Targets**. Keep it off the door itself when it is to work while somebody is inside: it would slide away with the door.

| Mode | |
|---|---|
| **While Inside** | on while somebody is there |
| **Stays On** | on for good |
| **Toggles** | on and off in turns |

A target that is no door is shown and hidden; a component of yours hears it as `ISwitched`. Anything with a body that moves sets it off, or **Only** one object.

**`Pickup2D`** is a coin or a key: whoever has an **`Inventory2D`** and touches it has one more **Item**. A `Trigger2D` with **Needs** `key` works only for
who has one, and **Uses It Up** if you like.

```csharp
GetComponent<Inventory2D>()!.Changed += (item, count) => label.Text = $"{item}: {count}";
```

## Frames that do something

An animation clip may name its frames, counted from 0:

```json
{ "frames": [0, 1, 2, 3], "frameRate": 10, "events": { "1": "step", "3": { "name": "hit", "value": "2" } } }
```

A component on the same object hears them:

```csharp
public sealed class Feet : Component, IAnimationEvents
{
    public void OnAnimationEvent(string name) => GetComponent<AudioSource>()?.Play();
}
```

An event with a value comes with it when the component asks for the whole event:

```csharp
public void OnAnimationEvent(AnimationEvent said)
{
    if (said.Name == "hit") Strike(said.Number);   // Value is the text, Number the same as a number
}
```

In code, `SpriteAnimator.FrameEvent` and `FrameEventWithValue` say the same. No event is lost when a frame of the game takes long.

## Effects

`SpriteEffect` puts ready effects on the `SpriteRenderer` or `Tilemap` of its object, without a shader or a material. Up to three work
together: a rainbow with an outline, fire with a glow.

| Kind | What it does | Size (pixels of the picture) |
|---|---|---|
| `Outline`, `Glow`, `Shadow` | a rim, light that breathes, a shadow behind the picture | how thick, how far |
| `Tint`, `Grey`, `Rainbow` | one colour, no colours, all of them running | width of the bands |
| `Shine`, `Hologram`, `Glitch` | a band of light, a projection, torn rows | width of the band, the lines, the rows |
| `Fire`, `Ice`, `Ghost` | burns, is frozen, is half gone | size of flames, cracks, wavering |
| `Wave`, `Sway` | moves like water (over a whole tilemap too), bends in the wind | size of the waves, how far it bends |
| `Dissolve`, `Pixels` | falls apart with a burning edge, gets coarse | size of the pieces, of the pixels |

`Amount` is how much of it (0 to 1), `Speed` how fast; a `Size` of 0 and a see-through `Color` are the effect's own.

```csharp
player.Effect(SpriteEffectKind.Rainbow);                         // on
await enemy.EffectTo(SpriteEffectKind.Dissolve, 1f, 0.8f);       // falls apart in 0.8 seconds
enemy.Destroy();
player.RemoveEffect();                                           // all off
```

Sprites with the same picture and the same effect are drawn together. All effects are one built-in shader, so exported games, the
browser included, have them without compiling anything. A sprite with a material of its own keeps it and shows no effects; how to
write a shader is in [materials](../graphics/materials-and-lighting.md).

The starter games `platformer-2d`, `arena-2d` and `rpg-2d` use the camera, the layers and the platforms from here.


## What is drawn over what

Every sprite, tilemap and 2D particle system has a **Sorting Layer** and a **Sorting Order**. The layer decides first, then the order: higher is over lower.
Of equal ones the one made later is on top.

**Layers** are the project's own: **Edit > Project Settings > Drawing layers**. The first in the list is the farthest away, the last is over all the others. Drag them
to change that, for the whole game at once. Scenes keep a layer's number and not its name, so it can be renamed. What is on a layer that was taken away counts as
on Default. A project with Default alone works as it did before there were layers; with more of them an order goes from -32767 to 32767.

```csharp
GetComponent<SpriteRenderer>()!.SortingLayer = Scene.SortingLayers["Characters"];
```

**Sort by Y** on a layer is for games seen from above: of things with the same order, what stands lower is drawn over what stands higher. An object stands
where its position is; **Sorting Offset** moves that up (or down, when negative), for instance to the feet of a picture whose pivot is in its middle. The Scene view
shows the line of what is selected. Tilemaps on such a layer are sorted row by row.

**SortingGroup2D** on the parent of a character made of many sprites gives all of it one place: nothing gets between its parts, which keep their own layers and orders
among themselves. Of a group inside a group only the outer one counts.

## Panels, platforms and repeated pictures

`SpriteRenderer.DrawMode` says how a picture fills the sprite's **Size**:

| Mode | |
|---|---|
| `Simple` | The whole picture is stretched. |
| `Sliced` | The border keeps its size and only what is inside is stretched, so a panel or a platform can have any size. |
| `Tiled` | The picture is repeated: ground, water, a fence. With a border the edges stay and what is inside is repeated. **Scroll** moves it, in units a second. |

The border comes from the [Sprite Cutter](assets.md); **Border** on the component replaces it. How large a texel is comes from **Pixels Per Unit** of the picture
and the object's scale: change **Size** (the Rect tool does), not the scale, and the corners stay as they are. A border that does not fit shrinks evenly.
Only the copies in view are drawn. A sprite that would show more than 1024 of them is stretched instead, with a warning in the Console.
A `SpriteEffect` does nothing on a sliced or tiled sprite; a material and a normal map work.
