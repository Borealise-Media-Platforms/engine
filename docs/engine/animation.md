# Sprite Animation

Frame-by-frame animation from sprite sheets.

## Clips (`.brlsanim`)

```json
{
  "schemaVersion": 1,
  "texture": "asset:0f5e0000-0000-4000-8000-000000000040",
  "frameWidth": 16,
  "frameHeight": 16,
  "columns": 4,
  "frames": [0, 1, 2, 1],
  "frameRate": 8,
  "loop": true
}
```

- **Sheet layout.** The sheet is a grid of `frameWidth × frameHeight` cells, counted from the image's top-left. Sheet index `n` is at column `n % columns`, row `n / columns`.
- **Gaps.** `margin` (around the sheet) and `spacing` (between the cells) are in texels, 0 when left out.
- **Frames.** `frames` lists sheet indices in playback order, and may repeat them.
- **Rate and looping.** `frameRate` is in frames per second, from 0 to 240. `loop` defaults to true.
- **There and back.** With `"pingPong": true` the frames go forward and then back; with `"loop": false` too, there and back once.
- **What is said of single frames** is by the frame's place in `frames`, counted from 0:

```json
{
  "durations": { "3": 0.4 },
  "events": { "1": "step", "3": { "name": "hit", "value": "2" } },
  "pivot": [0.5, 0],
  "pivots": { "3": [0.4, 0] }
}
```

  - `durations`: seconds the frame stays, instead of what `frameRate` says.
  - `events`: what [scripts hear](game-2d.md#frames-that-do-something) when it shows, a name or a name with a value.
  - `pivot`: where the pictures are held, `[0, 0]` at the bottom left and `[1, 1]` at the top right; `pivots` for single frames. Without them the sprite's own pivot stays.
- **Validation.** The asset importer and the runtime use the same parser (`SpriteAnimationClip`, in Serialization). An invalid clip fails import, and the editor and `brls build` show every problem with its JSON path.
- **Dependencies.** The sheet texture is recorded as a dependency.
- **Sharp pixel art.** Give the sheet the `point` filter.

The editor makes these files by clicking on the sheet: the [Sprite Animation editor](../editor/editor.md#sprite-animation-editor).

## Components

- **`SpriteRenderer.SourceRect`** selects part of the texture in texels from the top-left. Zero size means the whole texture.
- **`SpriteAnimator`** drives the `SpriteRenderer` on its own GameObject by setting its `Texture` and `SourceRect`.
  - Settings: `Clip`, `Speed`, `PlayOnStart`.
  - Runtime state: `IsPlaying`, `CurrentClip`, `Frame`, `PlaybackTime`, and the `Finished` event, raised once when a non-looping clip ends.

```csharp
public sealed class HeroAnimation : Component
{
    [AssetType(AssetTypes.Animation)] public AssetRef Idle, Run, Jump;

    public override void Update()
    {
        var animator = GameObject.GetComponent<SpriteAnimator>()!;
        var body = GameObject.GetComponent<Rigidbody2D>()!;
        // Saying which clip should show every frame is fine: Play ignores the clip that is already playing.
        animator.Play(!grounded ? Jump : MathF.Abs(body.Velocity.X) > 0.1f ? Run : Idle);
    }
}
```

`Play(clip, restart: true)` restarts a clip. `Pause`, `Resume` and `Stop` (which shows the first frame) control playback.

## States

For more than a few clips, let an animator controller choose: states that play clips, and transitions with conditions. It is the same
`.brlsanimator` as for [models](models.md#animator-controllers), with the same parameters, exit times and any-state transitions, made in
the same [Animator window](../editor/editor.md#animator). Here a state's `clip` names a sprite animation:

```json
{ "schemaVersion": 1,
  "parameters": { "running": { "type": "bool" }, "hit": { "type": "trigger" } },
  "states": [
    { "name": "Idle", "clip": "asset:0f5e0000-0000-4000-8000-000000000041" },
    { "name": "Run", "clip": "asset:0f5e0000-0000-4000-8000-000000000042" },
    { "name": "Hit", "clip": "asset:0f5e0000-0000-4000-8000-000000000043", "loop": false } ],
  "transitions": [
    { "from": "Idle", "to": "Run", "conditions": [ { "parameter": "running", "is": true } ] },
    { "from": "Run", "to": "Idle", "conditions": [ { "parameter": "running", "is": false } ] },
    { "from": "*", "to": "Hit", "conditions": [ { "parameter": "hit" } ] },
    { "from": "Hit", "to": "Idle", "exitTime": 1 } ] }
```

Put a `SpriteAnimatorController` next to the `SpriteAnimator` and give it the controller. Then one line from the game is enough:

```csharp
GetComponent<SpriteAnimatorController>()!.SetBool("running", MathF.Abs(speed) > 0.1f);
```

- The controller decides what plays: the animator's own `Clip` and `PlayOnStart` do not matter then.
- `"loop": false` on a state stops any clip at its end. A clip that plays once stops there in a state that loops, too.
- Pictures change at once: the `duration` of a transition means nothing for sprites.

Clips are read through the scene's text asset reader, so exported games load them from the content packages. Each animator parses a clip once, and again when its file changes during play. A missing or invalid clip logs one error and leaves the sprite unchanged.

## Limitations

- One picture changes for the next at once: sprites do not fade into each other between clips.
- A controller has one layer.
- Clips cannot animate properties other than the sprite (position, color, ...).
