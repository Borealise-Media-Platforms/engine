# Physics2D

`Borealise.Engine.Physics2D` adds rigid-body physics to scenes. The simulation is **Box2D v3** through
[Box2D.NET](https://github.com/ikpil/Box2D.NET) (3.1.654), a pure C# port. Box2D and Box2D.NET are both MIT-licensed.
The package's nuspec omits the license field, but the repository's LICENSE is MIT.

Box2D types never appear in the public API: game code sees engine components, `Vector2` and degrees. The project references only Scenes (enforced: no Graphics, Platform or Assets).

**Why a library instead of a custom solver:**

- Stable stacking, continuous collision, sleeping, and well-tuned friction and restitution are years of work in Box2D.
- A homegrown impulse solver would need the same work before it could be trusted.
- Box2D.NET is pure C#, so the game needs no extra native binaries.
- Its MIT license allows commercial use.

## Components

| Component | Settings |
|---|---|
| `Rigidbody2D` | `BodyType` (`Dynamic`, `Kinematic`, `Static`), `GravityScale`, `LinearDamping`, `AngularDamping`, `FixedRotation`, `Continuous` (bullet CCD), `ChildColliders`, `SmoothMotion` |
| `BoxCollider2D` | `Size`, plus the common collider settings |
| `CircleCollider2D` | `Radius` (scaled by the larger axis of the transform's scale), plus the common collider settings |
| `CapsuleCollider2D` | `Size`, the round ends included; the best shape for a character, it does not catch on edges |
| `PolygonCollider2D` | `Points`, the corners one after the other; may bend inwards. While its edges cross, the line around all of them is solid |
| `TilemapCollider2D` | `IgnoredTiles`; the outline of the solid tiles, with a shape for each kind of tile (see [tilemaps](tilemaps.md)) |

Common collider settings: `IsTrigger`, `Offset`, `Density` (mass = density × area), `Friction` (0.6), `Bounciness` (0–1), `Layer`, `OneWay`.

**How components become bodies:**

- A collider without a `Rigidbody2D` on the same GameObject is **static**.
- Colliders on the same GameObject as a `Rigidbody2D` form its shape.
- With `ChildColliders` the colliders of its children belong to the body too and move with it: a sword in a hand. A child with a `Rigidbody2D` or a `Door2D` of its own stays by itself. On for new bodies; bodies from scenes saved before the setting have it off and behave as they did.

**Runtime API on `Rigidbody2D`:**

- `Velocity` and `AngularVelocity` (degrees per second). Before the scene runs, these set the initial values.
- `Mass`.
- `Position` and `Rotation`: where the body really is, see [smooth motion](#smooth-motion).
- `MoveTo(position)` moves a kinematic body there over the next step, `Teleport(position)` puts it there at once.
- `IsTouching(mask)`: whether it touches something solid; `collider.Contacts(list)` says what.
- `DropThrough(seconds)`: falls through one-way platforms for that long.
- `AddForce(force, ForceMode2D.Force | Impulse)` and `AddTorque`. Both work on dynamic bodies only.

## Layers

Every collider is on a layer, 0 (Default) to 31. Name the layers in **Project Settings > Physics** and take away the ticks of those that shall
pass through each other. The list and the table are the same for 2D and 3D. Scenes keep the number, so a layer can be renamed at any time.

```csharp
[PhysicsLayer] public int Bullets;                    // Properties shows the names
Physics2D.IgnoreLayerCollision(Bullets, Bullets);     // until the game ends
uint ground = Physics2D.Mask("Ground", "Crates");     // for queries; an unknown name is an error
```

A project file with a `physics` section does not open in an engine from before the layers. The section is written only once a layer is named or a tick taken away.

## One-way platforms

A collider with `OneWay` holds what comes from its top and lets through what comes from below or the sides. The top is the object's own up. It
works for a tilemap too. Rays that go up through a platform do not see it.

## Smooth motion

The physics runs 60 steps a second, whatever the screen does. A body with `SmoothMotion` is shown between its last two steps, so it moves evenly
on a 144 Hz screen, at most one step late. In `Update` and `LateUpdate` its transform is where it is shown, and cameras follow that; in
`FixedUpdate` it is where the body is. `body.Position` is always the real place. On for new bodies, off for those of older scenes.

## Bodies moved by code

A kinematic body whose transform is changed goes there over the next step and pushes and carries what is in its way, up to 2 units a step.
Farther is a jump, past everything between. `Door2D` pushes the same way. Say it outright with `MoveTo` and `Teleport`.

## Characters moved by code

`CharacterController2D` moves an object by a script and keeps it out of walls. Its shape and layer are those of the `CapsuleCollider2D` beside it.
[`Walker2D`](game-2d.md#somebody-who-walks-walker2d) uses it for walking and jumping; this is for a movement of your own:

```csharp
public override void FixedUpdate()
{
    var body = GetComponent<CharacterController2D>()!;
    _fall = body.IsGrounded ? 0f : _fall - 40f * Time.DeltaTime;
    var touched = body.Move(new Vector2(Input.GetAxis("Horizontal") * 6f, _fall) * Time.DeltaTime);
    if ((touched & CharacterCollision2D.Above) != 0) _fall = 0f;
}
```

- `Move(motion)`: seen from the side. It follows slopes up to **Slope Limit**, takes steps up to **Step Offset** and stays on the ground down both.
  `Slide(motion)`: seen from above, along what is in the way. Both take units, not units per second, and belong in FixedUpdate.
- `IsGrounded`, `Ground`, `GroundNormal`, `GroundVelocity`. What moves under it carries it along by itself.
- **Push Force**: how hard it pushes loose bodies, in newtons. With 0 they stop it like a wall.
- `DropThrough(seconds)`: down through one-way platforms. `Squeezed`: a door or a press leaves it no room.

It gets a kinematic `Rigidbody2D` when the scene starts, so triggers and `Pickup2D` notice it. Two characters are walls to each other but get no
`OnCollisionEnter2D`: for an enemy that hurts, give it a trigger, or put both on layers that pass through each other.

## Callbacks

Implement the interfaces on any component of a GameObject that has a collider. Each interface method has a default implementation, so implement only what you need.

```csharp
public sealed class Coin : Component, ITriggerHandler2D
{
    public void OnTriggerEnter2D(Collider2D other)
    {
        if (other.GameObject.Name == "Player") GameObject.Scene.Destroy(GameObject);
    }
}

public sealed class Crate : Component, ICollisionHandler2D
{
    public void OnCollisionEnter2D(Collision2D c) => Log.Info($"hit {c.GameObject.Name}, normal {c.Normal}");
}
```

- **Who is told.** The object of the collider, and the object of the body it is part of.
- **Pairs.** Enter and exit are told once per pair of colliders, however many shapes of a tilemap a body moves over.
- **Collisions.** `OnCollisionEnter2D` and `OnCollisionExit2D` receive a `Collision2D`.
  - It contains `Collider`, `Other`, `GameObject` (the other object), `Rigidbody` (the other body), `Normal` and `Point`.
  - `Normal` points from the receiving collider towards the other one.
  - Both sides are called.
  - When `Other` is a tilemap's collider, `Tile` is the cell that was touched and `HasTag("ice")` asks for a tag of its [tile set](tilemaps.md#tile-sets-brlstiles). In exits there is no point any more, so `Tile` is null.
- **Triggers.** `OnTriggerEnter2D` and `OnTriggerExit2D` receive the other collider. Both the trigger and the visitor are called.
- **When.** Callbacks run after the physics step, with the scene's script exception handling: an exception is logged with context and the frame continues.
- **Removed colliders.** When a collider is disabled or destroyed, the other side receives an exit with the next physics step. Box2D itself reports nothing for removed shapes; the engine generates the exit.

## Queries

```csharp
if (Physics2D.Raycast((Vector2)Transform.Position, Vector2.Down, 1.1f) is { } hit) { /* grounded: hit.Collider, hit.Point, hit.Normal, hit.Distance */ }
Physics2D.Gravity = new Vector2(0, -20);
foreach (var near in Physics2D.OverlapCircle(place, 3f, mask)) { /* an explosion */ }
Physics2D.OverlapCircle(place, 3f, list, mask);              // every frame: into a list of yours, without garbage
Physics2D.CircleCast(from, 0.4f, Vector2.Right, 5f, mask);   // what a moved circle hits first
Physics2D.RaycastAll(from, Vector2.Right, 20f);              // everything along it, the closest first
```

- Also `OverlapBox`, `OverlapPoint` and `BoxCast`. Each collider is found once. `triggers: true` finds triggers too.

- A hit on a tilemap has the cell in `hit.Tile`, and `hit.HasTag("ice")`: what the player stands on.
- Queries ignore triggers unless asked, and ray casts colliders that contain the ray's origin. A character can therefore cast from inside its own collider for ground checks.
- `Physics2D` works on the scene whose callbacks are running. Outside callbacks, use `PhysicsWorld2D.For(scene)`.

## How it runs

- **One world per scene.** Each scene with physics components has one `PhysicsWorld2D`. It is an ECS `GameSystem` with `Order = 1000`.
  - Each fixed step, it runs after the components' `FixedUpdate` and after ECS systems with the default order. Forces applied in `FixedUpdate` therefore take effect in the same step.
  - It steps Box2D with 4 substeps.
- **Lifetime.** The world is created by the first physics component of a running scene. The Box2D world is freed when the last body goes away, or on `Scene.Unload`, because Box2D limits the number of live worlds per process. Scenes that are not running (the editor's edit scene) have no physics.
- **Rebuilds.**
  - Adding, enabling, disabling or destroying a physics component, or changing its shape or body type, marks the GameObject dirty.
  - Gravity scale, damping, rotation lock, density, friction, bounce and layer change on the body as it is: it keeps its contacts and forces.
  - The body is rebuilt at the next settled point: the next step, a ray cast, or access to `Velocity`, `Mass` or forces. It is never rebuilt half-way through a teardown.
  - A rebuild keeps the body's velocity.
- **Transforms.**
  - Before each step, a transform moved by game code teleports its body (a kinematic one moves there), and a scale change rebuilds it.
  - After the step, dynamic and kinematic bodies write their position and rotation back to the transform.
- **Threading.** Box2D.NET keeps worlds in a process-wide table, so creating and destroying worlds is serialized with a lock. Stepping different scenes' worlds is independent.

## In the Scene view

A selected `Walker2D` shows how high and how far it jumps.

- **Points of a polygon.** "Edit points" in Properties, or the collider shapes button above the scene. Drag a point, click an edge to add one,
  Alt+click a point to remove it. Edges that cross are red. Works on the active object.
- **From picture** makes the points from what can be seen of the sprite on the same object: its largest part, at most 24 points.
- **Platforms.** An arrow shows the side a `OneWay` collider holds from.
- **What the game asks.** The crosshair button above the scene draws rays, circles and boxes while the game plays, also in a pause. Yellow found
  something, blue did not. Older ones are fainter.

## Limitations

- Joints, agents and moving platforms: [ready parts for 2D games](game-2d.md).
- Rebuilding a body (for example after changing `Size`) ends its current contacts and starts them again, so exit and enter callbacks fire.
