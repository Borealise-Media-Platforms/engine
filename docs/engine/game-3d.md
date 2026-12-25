# Ready parts for 3D games

Somebody who walks, a camera behind them and enemies who find their way: as components to add in the editor (**Add Component**).
`brls new Isle --template island-3d` is a finished game made of them. The 2D ones are in [game-2d.md](game-2d.md).

## Walking: `Walker3D`

Put it on an object whose origin is between its feet. It brings a `CharacterController`, whose **Radius** and **Height** say how large it is.
W A S D or the left stick walks where the camera looks, Shift or the pressed stick runs, Space or A jumps.

| | |
|---|---|
| **Speed**, **Run Speed** | meters per second |
| **Jump Height** | meters; 0 for somebody who does not jump |
| **Gravity**, **Acceleration** | how heavy and how nimble it feels |
| **Turn Speed** | degrees a second towards where it walks |
| **Uses Controls** | off: a script says where, with `Direction`, `Runs` and `Jump()` |

A jump pressed a little too early, or just after an edge, still counts. It goes down stairs and slopes without hopping, and platforms take it
along. `Throw(velocity)` is for jump pads and hits, `Teleport(place)` for starting again, `Jumped` and `Landed` for sounds.

An animated model on the same object or right below it needs no code: when its [animator controller](models.md) has a number `Speed` or
a bool `Grounded`, they are set.

## The camera: `CameraFollow3D`

Put it on the object with the `Camera` and set **Target**.

- **Distance** is how far behind it is. The wheel changes it between **Min Distance** and **Max Distance**.
- **Distance 0 is first person**: it looks through the target's eyes, at **Offset** above its feet. Set the other two to 0 as well.
- **Shoulder** moves it to the side.
- The mouse, the right stick or a finger's stick turns it. **Lock Mouse** hides the cursor and holds it. Without that the mouse turns the view
  while its right button is down.
- It comes nearer when a wall is in between. What moves by itself, such as a crate, is no wall.

It lets the cursor go by itself while `Time.TimeScale` is 0 and while somebody is talking, so menus and answers can be clicked.
`CameraFollow3D.Shake(0.3f)` shakes the view.

## Finding the way: `Agent3D`

Walks up stairs and slopes, over bridges and around walls, on as many floors as there are. **There is nothing to bake.** It feels the level with
rays where it looks for a way, and remembers it for all agents of its size.

| Task | |
|---|---|
| **Chase** | after the target while it is within **Sight** (with **Needs To See**, only when no wall is between them) |
| **Flee** | away from it |
| **Patrol** | from one of its **Points** (empty objects) to the next |
| **Guard** | patrols, goes after the target when it notices it, and back when it has lost it |
| **Wander** | strolls around where it started |
| **Wait** | until code says `GoTo(place)`; then `Arrived` or `NoWay` |

**Step Height** is how high it climbs at once, **Drop Height** how far down it dares. Beside a `Walker3D` it walks with that one, else with the
`CharacterController`, else it is just moved.

- Doors and corridors have to be at least a meter and a half wide for somebody with the usual **Radius** of 0.4.
- It walks around everything without a `Rigidbody`. Crates and other people are not in its map; when one stops it, it tries again.
- A wall that came or went while the game runs, such as a door: call `Agent3D.WorldChanged()`.
- A long way through a large level takes some frames to find. It does not jump or climb ladders.

## Platforms: `MovingPlatform3D`

Takes a kinematic body to **Travel** and back.

## With others

All of these work with a `SharedObject` ([playing together](rooms.md)): on the other players' computers they stand back, and the object goes
where its owner's computer says.

3D games run on Windows, Linux and Android, with Vulkan 1.3 or, on older computers and phones, with OpenGL. They run in a browser too: keep them small
there ([what it costs](../build-system/web-export.md#limits)).
