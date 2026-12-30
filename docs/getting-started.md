# Getting Started

This walkthrough creates a game, runs it, edits it in the editor, and exports a build that runs on its own. You need the .NET 10 SDK and a graphics card with Vulkan 1.3 or, for older ones, OpenGL 3.3. Install the [LunarG Vulkan SDK](https://vulkan.lunarg.com/) as well if you want validation-layer checks in development builds.

## A finished game in the first minute

Seven templates are complete small games, with a title, an end, sound, points, keyboard and gamepad. Make one, play it, then
change it: its README says what to change first, and its scripts are short and commented.

```bash
brls new Fox --template platformer-2d && brls run Fox
```

| Template | Game |
|---|---|
| `platformer-2d` | Two levels of running and jumping: coins, slimes, spikes, moving platforms, checkpoints |
| `arena-2d` | Seen from above, five waves of enemies and a boss, with mouse, keyboard only, or both sticks |
| `rpg-2d` | A role-playing game: a village, a forest and a cave, conversations with answers, quests, a sword, saving. People, chests and gates are plain text files |
| `together-2d` | For up to eight in one [room](engine/rooms.md), joined by a link: collect coins, ram the others and theirs fall out |
| `blocks-2d` | A small platformer without a line of code, made of [blocks](engine/blocks.md) you drag |
| `island-3d` | An island to walk, run and jump on: light the lanterns, keep away from guards who see you and find their way to you |
| `marble-3d` | A marble on a floating course in 3D: a ferry, a sweeper, a jump pad, crystals and stars |

A name can have spaces and accents (`brls new "Żółta Łódź" ...`): players see it so, the folder, the program and the code are called `ZoltaLodz`.

Not a game? `brls new Todo --template tasks-app` is a finished to-do app, and `--profile app` an empty one ([apps](engine/apps.md)).

The project hub of the editor offers the same ones. Their pictures, sounds and scenes are made by `scripts/starter-games/make.py`
in the engine's sources; nothing in them is anybody else's, and what you make of them is yours. The 2D ones also run in a
browser ([web export](build-system/web-export.md)).

## 1. Create a project

Start the editor without a project (`scripts\brls.cmd editor`, or run `Borealise.Engine.Editor.exe`). The **Project Hub** opens. It lists recent projects, creates a new one (name, location, **2D or 3D** profile, then a template of that profile), or opens an existing folder. See [project profiles](engine/project-profiles.md). The command line does the same:

```bash
scripts\brls.cmd new MyGame --template basic-2d --path C:\Games
scripts\brls.cmd new My3DGame --profile 3d --path C:\Games
```

`basic-2d` is a player moved by a C# component, a goal, and a `.brlss` mission. `empty-2d` is a camera in an empty scene. `empty-3d` is a perspective camera with a directional and an ambient light. `brls new --list` names them all. `brls new` needs a profile: `--profile 2d|3d`, or a template, which implies one.

```text
MyGame/
├── MyGame.brlsproj          name, startup scene, window, build profiles
├── Assets/                  scenes, textures, clips, materials, scripts, sounds (each with a .meta GUID)
├── Scripts/                 C# game components (a class library)
├── Settings/content.key     encrypts exported content; commit it
├── Library/                 caches; never commit
└── Builds/                  exported games; never commit
```

## 2. Run it

```bash
scripts\brls.cmd run C:\Games\MyGame
```

The first run compiles `Scripts/`. Later runs reuse the build until a `.cs` file changes.

## 3. Edit it

```bash
scripts\brls.cmd editor C:\Games\MyGame
```

- **Structure, Scene and Properties:** click an object in the scene or in Structure on the left, drag it where you want it, and change its components on the right. **Add Component** at the bottom of Properties lists the built-ins by group, each with a sentence about it.
- **Project**, below: drag a picture onto the scene to make a sprite of it, or click a file to see its import settings.
- **Play (Ctrl+P):** plays a copy of the scene. Changes made while playing are gone after Stop.
- **Undo (Ctrl+Z) and redo (Ctrl+Y):** cover every scene edit.
- **Screens:** right-click in Project, **Create > UI Layout**, and lay out a menu or a counter with the mouse. What it shows and what its buttons do is chosen from lists ([a UI without code](ui/ui-system.md#a-ui-without-code)).
- **Ready parts:** a camera that follows, doors, pickups, enemies that find their way ([2D](engine/game-2d.md), [3D](engine/game-3d.md)).
- **C# hot reload:** save a `.cs` file in `Scripts/` and the editor recompiles and swaps the components while keeping scene data.
- **Script debugging:** select a `.brlss` asset, click a line number to set a breakpoint, then play. See the [script debugger](scripting/language.md#debugging).
- **Profiling:** the **Profiler** panel shows where frame time goes. See [profiling](engine/profiling.md).

## 4. Write gameplay

**C# components** (in `Scripts/`):

```csharp
using Borealise.Engine;
using Borealise.Engine.Mathematics;

public sealed class Spinner : Component
{
    public float DegreesPerSecond = 90f;   // public fields and [SerializeField] properties are saved and shown in Properties

    public override void Update() => Transform.Rotation2D += DegreesPerSecond * Time.DeltaTime;
}
```

No registration or ids are needed: a component is saved under its `Namespace.Class` name. After renaming a class, add `[ComponentAlias("Old.Namespace.OldName")]` so existing scenes still load.

`.meta` files hold each asset's GUID. The editor creates them for new assets (so does `brls build`, with a reminder to commit them). Never write them by hand; keep them in version control next to their assets. New projects have a `.gitignore` and a `.gitattributes` ([version control](engine/assets.md#version-control)). C# files in `Scripts/` have none.

Lifecycle: `Awake`, `OnEnable`, `Start`, `FixedUpdate`, `Update`, `LateUpdate`, `OnDisable`, `OnDestroy`. Physics callbacks come from `ICollisionHandler2D` and `ITriggerHandler2D`. Facades: `Time`, `Input`, `SceneManager`, `Physics2D`, `Prefab`.

**Missions and gameplay scripts** (`.brlss`, sandboxed, coroutine-based):

```text
mission "tutorial" {
    on start { objective.activate("move") }
    objective "move" {
        description = "Walk to the door"
        wait until player.distance_to("Door") < 1
        audio.play("Chime")
        mission.complete()
    }
}
```

Run a script with a `MissionRunner` component (`Script`, `StartMission`).

## 5. Export

In the editor, use the **Build** menu:

- **Build Settings** chooses the profile (debug or release) and shows the output folder.
- **Build** (Ctrl+B) and **Build and Run** (Ctrl+Shift+B) export the game. **Validate Project** checks it without exporting.
- **Publish for the Browser** makes a ZIP for itch.io, **Publish for Android** an APK. **Run on a Phone** starts the game on a phone that is connected, with its log in the Console. They fetch the tools they need after asking.
- Builds run in the background; Build Settings shows how far they are and stops them, problems appear in the Console with what to do about them. Unsaved scene changes are offered for saving first, because builds use the files on disk.

Or from the command line:

```bash
scripts\brls.cmd build C:\Games\MyGame --configuration release --run
C:\Games\MyGame\Builds\release\MyGame.exe
```

The output folder contains `MyGame.exe`, the dependency folders (`Dependencies/Managed`, `Dependencies/Native`, `Dependencies/Runtime`) and the signed, encrypted content packages (`.brlspack`) in `MyGame_Data/` (`globals`, `defaultresources`, one `levelN` per scene, and `sharedassets`/`resources` when needed). It needs no .NET installation and no editor, and the build validates it before replacing the previous one. A build cannot be opened as a project. See [building](build-system/building.md) and [packages](architecture/virtual-filesystem.md).

## Samples

| Sample | Shows |
|---|---|
| `samples/Platformer` | A complete small level. A physics player with run/jump animations and sounds, a tilemap level with collision, trigger coins, a mission (collect the coins, then reach the flag), lights and a follow camera. A test plays it with simulated input. |
| `samples/SceneDemo` | Scenes and prefabs, C# hot reload, a multi-objective mission with a chime, animated coins, a physics crate pile on a tilemap, lights and a custom-shader material (Tab switches scenes) |
| `samples/UIShowcase` | Game UI and text |
| `samples/Showcase3D`, `samples/TerrainDemo` | 3D models, lights and shadows; terrain with roads and rivers |
| `samples/HelloWorld` | The renderer used directly, without scenes |

```bash
scripts\brls.cmd run samples\Platformer          # A/D run, Space jump
scripts\brls.cmd editor samples\Platformer
```
