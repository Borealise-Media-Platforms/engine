<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/brlsengine-logo.png">
    <img src="docs/images/brlsengine-logo-dark.png" alt="Borealise.Engine" width="420">
  </picture>
</p>

<p align="center">
  <strong>A modular 2D and 3D game engine in C#, built on Vulkan and .NET 10.</strong><br>
  Build games with the mouse, with blocks or in C#, edit them live, and ship games whose content is sealed in signed packages.
</p>

<p align="center">
  <a href="https://github.com/Borealise-Media-Platforms/engine/actions/workflows/build.yml"><img src="https://github.com/Borealise-Media-Platforms/engine/actions/workflows/build.yml/badge.svg" alt="Build"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT License"></a>
  <img src="https://img.shields.io/badge/.NET-10-512BD4.svg" alt=".NET 10">
  <img src="https://img.shields.io/badge/Vulkan-1.3%2B-AC162C.svg" alt="Vulkan 1.3+">
  <img src="https://img.shields.io/badge/games%20for-Windows%20%7C%20Linux%20%7C%20Android%20%7C%20Web-0078D4.svg" alt="Games for Windows, Linux, Android and the web">
</p>

---

## Why Borealise.Engine

- **One engine, two worlds.** A project picks a 2D or 3D profile. The engine loads only the modules the game actually
  uses, and the export contains only those modules.
- **As much code as you like.** Screens, doors, pickups, patrols and effects come ready and are set up in the editor; blocks and
  C# are there for the rest.
- **C# all the way down.** Engine, editor, tooling and gameplay share one language. Game code hot-reloads into a
  collectible `AssemblyLoadContext` while the editor keeps running.
- **A scripting language of its own.** `.brlss` compiles to bytecode for the engine's VM. It comes with missions and
  objectives, persistence and a debugger, for designers who should not need a C# toolchain.
- **Exports that don't ship your project folder.** Games read content through a virtual file system. The content
  lives in compressed, encrypted and signed `.brlspack` packages. C# runs JIT-compiled, or ahead of time as one native
  executable with NativeAOT.
- **Rules enforced by tests.** Module boundaries (Vulkan stays inside the backend, gameplay never sees backend types)
  are checked from the project graph by the test suite.
- **Every build is traceable.** Engine, editor, CLI, packages and exported games all carry the same
  `MAJOR.DDMM.PATCH.BUILD` version, commit and build id.

## Features

| Area | What you get |
|---|---|
| Rendering | Vulkan 1.3+ backend (Silk.NET, VMA, shaderc): sprites, meshes, instancing, skinning and blend shapes, PBR materials, directional, point and spot shadows, tone mapping, texture streaming, 2D lighting. OpenGL 3.3 and WebGL 2 where Vulkan 1.3 is missing |
| World | Hybrid ECS with a GameObject API, scenes and prefabs, tilemaps, sprite animation, particle systems in 2D and 3D, terrain with roads, rivers and foliage |
| Physics | Box2D for 2D, BepuPhysics v2 for 3D: rigidbodies, colliders, callbacks, ray casts, character collision |
| Audio | OpenAL output with spatial audio, a mixer with buses and effects, streamed decoding |
| Ready parts | A camera that follows, tweens, enemies that find their way, triggers, doors, pickups and an inventory, 16 sprite effects, conversations and cutscenes, saving, touch controls, rooms to play together |
| Assets | Stable GUIDs and `.meta` sidecars; importers for images, fonts, audio, Aseprite, Tiled and LDtk files, FBX, glTF and GLB models with LODs |
| UI | Screens laid out with the mouse, joined to the game without code, checked on phones and tablets and coloured by themes; the same in C#; splash and loading screens; and an embedded Chromium browser that renders pages onto sprites and meshes |
| Editor | For Windows and Linux: Play Mode, gizmos, undo and redo, groups and snapping, UI editor, animator, timeline, conversations, C# editor with completion, hot reload, script debugging |
| Diagnostics | In-game HUD, profiler with GPU timings, console, budgets, debug drawing, crash handler with dumps and reports |
| Shipping | Windows, Linux, Android and the browser; `brls` CLI, build profiles, build validator, signed packages, DLC packages (including DLC code), content bundles for user-made content, build reports |

## Quick start

**Only making a game?** You need no sources: [install the editor](https://borealise.app/engine/docs/start/) with one command, or take a
[release](https://github.com/Borealise-Media-Platforms/engine/releases).

To build the engine itself, you need the .NET 10 SDK (pinned in `global.json`) with the `wasm-tools` workload (`dotnet workload install
wasm-tools`: the browser host relinks its runtime), Windows x64 or Linux x64, and a GPU with Vulkan 1.3 or, for older ones, OpenGL 3.3. The
[LunarG Vulkan SDK](https://vulkan.lunarg.com/) is optional: it adds the validation layer that development builds use.

```bash
git clone https://github.com/Borealise-Media-Platforms/engine.git
cd engine
scripts\brls.cmd new MyGame --profile 2d           # or --profile 3d, or --template basic-2d
scripts\brls.cmd editor MyGame                     # edit; change Scripts/*.cs and watch it reload
scripts\brls.cmd build MyGame --configuration release --run
```

On Linux it is `scripts/brls` instead of `scripts\brls.cmd`.

The exported game lands in `MyGame\Builds\release\`. Next steps: [getting started](docs/getting-started.md) and
[building and exporting games](docs/build-system/building.md).

## Samples

```bash
scripts\brls.cmd run samples/Platformer
scripts\brls.cmd editor samples/Showcase3D
```

| Sample | Shows |
|---|---|
| `Platformer` | A complete 2D level: collect five coins, then reach the flag |
| `SceneDemo` | A tour of 2D features: physics, lighting, scene switching |
| `Showcase3D` | 3D models, materials, lights and shadows |
| `TerrainDemo` | Terrain, roads, rivers and foliage |
| `Particles2D`, `Particles3D` | Particle systems in both worlds |
| `UIShowcase` | Game UI and text |
| `Browser2D`, `Browser3D` | Web pages on sprites and meshes |
| `GalaxyServer` | A dedicated server without a window |
| `HelloWorld` | The renderer alone, with automation flags (`--frames 120 --screenshot shot.png --gpu-validation`) |

## Building the engine

```bash
dotnet build Borealise.Engine.sln            # development build
dotnet test --solution Borealise.Engine.sln  # the whole test suite
scripts\build.cmd Release              # pipeline build with a build number
scripts\Publish-Editor.ps1             # editor in a clean layout: the exe on top, libraries in Dependencies/Managed
scripts\Publish-Editor.ps1 -Runtime linux-x64   # the same for Linux
scripts\Package-Release.ps1 -Zip       # release without sources (after build.cmd Release): editor, brls, engine packages
```

GPU tests need a Vulkan 1.3 device and skip without one. Every pull request is built and tested on GitHub Actions, and a
merge to `main` that changes more than documents becomes a release ([versioning](docs/architecture/versioning.md)).

## Repository

| Path | Contents |
|---|---|
| `src/Engine` | Runtime modules and `GameHost`, the executable of exported games |
| `src/Editor` | UI-free editor services, the editor (Avalonia) and the API for editor extensions |
| `src/Tooling` | `brls` CLI, build and packaging pipeline, build server, obfuscator, development player, version generator |
| `samples`, `templates` | Sample games and `brls new` templates |
| `tests` | One xUnit v3 project per module, plus architecture rules |
| `docs` | Architecture and subsystem documentation |

## Documentation

**Making a game?** The [guides on borealise.app](https://borealise.app/engine/docs/) take you from installing it to publishing.

**Start here:** [Getting started](docs/getting-started.md) · [Architecture overview](docs/architecture/overview.md) ·
[Building and exporting](docs/build-system/building.md) · [Editor](docs/editor/editor.md) · [Editor extensions](docs/editor/extensions.md) · [Editor packages](docs/editor/packages.md)

<details>
<summary><strong>Engine</strong></summary>

- [Scenes, ECS, lifecycle, scene format, standalone runtime](docs/engine/scenes-and-runtime.md)
- [Input: keys, actions, contexts, touch, discoverable input sources](docs/engine/input.md)
- [Apps: programs that are no games](docs/engine/apps.md)
- [Ready parts for 2D games: camera, tweens, finding the way, joints, effects](docs/engine/game-2d.md)
- [Ready parts for 3D games: walking, the camera, finding the way](docs/engine/game-3d.md)
- [Blocks: programming without code](docs/engine/blocks.md)
- [Importing art: Aseprite, Tiled, LDtk](docs/engine/importing-art.md)
- [Telling a story: conversations, cutscenes, languages](docs/engine/story.md)
- [Playing together: rooms, shared objects, `brls host`](docs/engine/rooms.md)
- [Saving](docs/engine/saving.md)
- [Project profiles](docs/engine/project-profiles.md) and [engine modules](docs/engine/modules.md)
- [Assets: metas, GUIDs, importers, prefabs](docs/engine/assets.md) and [model import](docs/engine/models.md)
- [C# scripting and hot reload](docs/engine/csharp-scripting.md)
- [Physics 2D](docs/engine/physics2d.md) and [Physics 3D](docs/engine/physics3d.md)
- [Audio](docs/engine/audio.md) and [microphones and voice](docs/engine/voice.md), [sprite animation](docs/engine/animation.md), [tilemaps](docs/engine/tilemaps.md)
- [Particles](docs/engine/particles.md) and [terrain](docs/engine/terrain.md)
- [HTTP client for web APIs](docs/engine/http.md)
- [Local data protection (session tokens)](docs/engine/local-protection.md)
- [WebSocket client for live backend updates](docs/engine/websockets.md)
- [Discord: Rich Presence, invitations, friends](docs/engine/discord.md)
- [Embedded browser](docs/engine/browser.md) ([architecture](docs/architecture/embedded-browser.md))
- [Mathematics conventions](docs/engine/mathematics.md) and [JSON serialization](docs/serialization/json.md)

</details>

<details>
<summary><strong>Graphics and UI</strong></summary>

- [Rendering, frame loop, resource ownership](docs/graphics/rendering.md)
- [WebGL 2 and OpenGL 3.3 backend](docs/graphics/webgl.md)
- [Web platform: canvas window, DOM input, browser frame loop](docs/engine/web-platform.md)
- [Web export: games as a static site (`--target web`)](docs/build-system/web-export.md)
- [Android export: an APK for phones and emulators (`--target android`)](docs/build-system/android-export.md)
- [Build server: a game built on its own machine when its repository changes](docs/build-system/build-server.md)
- [Meshes, 3D cameras and 3D rendering](docs/graphics/meshes.md) 
- [Materials, lighting and shadows](docs/graphics/materials-and-lighting.md)
- [Game UI, text, fonts, splash and loading screens](docs/ui/ui-system.md): [without code](docs/ui/ui-system.md#a-ui-without-code), [themes](docs/ui/ui-system.md#themes-of-a-game)
- For UI in code: [reactivity](docs/ui/reactivity.md), [components and the design system](docs/ui/components.md), [screens and navigation](docs/ui/screens.md)

</details>

<details>
<summary><strong>Scripting</strong></summary>

- [`.brlss` language reference](docs/scripting/language.md)
- [Missions: lifecycle, script API, persistence](docs/scripting/missions.md)
- [Sandboxed C#: untrusted scripts in a CIL interpreter](docs/scripting/sandboxed-csharp.md)

</details>

<details>
<summary><strong>Shipping and operations</strong></summary>

- [Virtual file system and `.brlspack` packages](docs/architecture/virtual-filesystem.md)
- [Content bundles (`.brlsbundle`): untrusted content loaded at run time](docs/architecture/content-bundles.md)
- [Code obfuscation (`brls build --obfuscate`)](docs/architecture/obfuscation.md)
- [Ahead-of-time compilation (NativeAOT backend)](docs/architecture/il2cpp-aot-pipeline.md)
- [Engine versioning and CI](docs/architecture/versioning.md)
- [Logging](docs/engine/logging.md), [runtime diagnostics](docs/engine/diagnostics.md), [profiling](docs/engine/profiling.md)
- [Crash reporting](docs/engine/crash-reporting.md)

</details>

<details>
<summary><strong>Working on the engine</strong></summary>

- [How the editor is built](docs/editor/internals.md)
- [Networking: the transport and replication](docs/architecture/networking.md)
- From the time things were built, kept for their reasons: [the move to Vulkan](docs/graphics/vulkan-migration.md),
  [the 3D plan](docs/graphics/3d-plan.md) and [its evidence](docs/graphics/3d-acceptance.md), [the modules audit](docs/architecture/engine-composition-audit.md),
  [UI design notes](docs/ui/design-notes.md)

</details>

## Credits

Developed by **[nikt_ani_nic](https://github.com/niktaninic)**. Original by
[norelock](https://github.com/notnorelock) and [mrmatek11](https://github.com/mrmatek11).

Every game made with the engine says so while it loads: "Made with Borealise.Engine" and these names stand at the foot of its loading
screen, its splash and the start page of a browser build (`EngineCredits`). A game adds its own people with
`"loadingScreen": { "credits": "..." }` in its `.brlsproj`.

## License

Borealise.Engine is released under the [MIT License](LICENSE). Copyright (c) 2026 Norbert Podbiegły (Norelock).

Games made with the engine may use any license. A game that ships the engine's binaries must include this copyright
and permission notice, for example in its credits or a license file.
