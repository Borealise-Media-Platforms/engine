# Borealise.Engine Architecture Overview

The engine's projects, what each owns and what it may depend on. This document is the source of truth for module boundaries.
`tests/Borealise.Engine.Architecture.Tests` enforces the rules below by reading the `.csproj` graph.

## Toolchain

| Item | Choice | Notes |
|---|---|---|
| SDK | .NET 10 (`10.0.301`, pinned in `global.json`, rolls forward to newer feature bands) | `net10.0` for every project: .NET 11's runtime refuses CPUs without SSE4.2 (x86-64-v2), .NET 10's starts on any x64 |
| Packages | Central package management (`Directory.Packages.props`) | |
| Tests | xUnit v3 on Microsoft.Testing.Platform | Opted in via `global.json` `test.runner`; run `dotnet test` |
| Logging | `Microsoft.Extensions.Logging.Abstractions` | A package on .NET 10, referenced by every project (`Directory.Build.targets`) |
| Serialization | Newtonsoft.Json 13.0.4 | |
| Build quality | Nullable, `TreatWarningsAsErrors`, `AnalysisMode=Recommended`, code style enforced in build | |

## Module map

The lower a layer is, the less it knows. An arrow means "may reference".

```text
                         ┌────────────────────┐
                         │ Editor (Avalonia)  │
                         └─────────┬──────────┘
                                   │ may reference anything below
             ┌─────────────────────┼─────────────────────┐
             ▼                     ▼                     ▼
      Tooling (CLI, Build,   Runtime (game host,    Graphics.Vulkan / Windowing /
      Packaging, AssetComp.)  scene loop)           Input / Audio backends (Silk.NET)
             │                     │                     │
             └──────────┬──────────┴──────────┬──────────┘
                        ▼                     ▼
          Scene / ECS / Assets / Physics2D   Graphics (backend-agnostic API)
          Scripting.* (Language, Compiler, VM, Missions, Bindings)
                        │
                        ▼
           **Serialization** (Newtonsoft.Json, converters, registries)
                        │
                        ▼
              **Core** (timing, logging)     **Mathematics** (no dependencies)
```

### Projects

A project exists only where a boundary has real ownership or dependency value. Sub-areas live as folders.

| Project | Owns | May depend on |
|---|---|---|
| **Borealise.Engine.Core** | Game clock, fixed timestep, logging sinks, frame profiler (see [profiling](../engine/profiling.md)), low-level utilities | nothing |
| **Borealise.Engine.Mathematics** | Vectors, quaternion, matrix, color, shapes | nothing |
| **Borealise.Engine.Modules** | Project profiles (2D / 3D), their inference for older projects, the engine module catalog and the module resolver. See [project profiles](../engine/project-profiles.md) and [modules](../engine/modules.md) | nothing |
| **Borealise.Engine.Reactivity** | Signals, computed values, effects, scopes, batching, the cross-thread dispatcher. See [reactivity](../ui/reactivity.md) | nothing |
| **Borealise.Engine.Serialization** | JSON settings, math converters, later: type registry, schema versions, migrations | Mathematics |
| **Borealise.Engine.Graphics** | Renderer2D, SpriteBatch (per-sprite materials), Camera2D, materials, resources, image decoding (no backend types). Material assets and 2D lighting: see [materials and lighting](../graphics/materials-and-lighting.md) | Core, Mathematics, StbImageSharp |
| **Borealise.Engine.Graphics.Vulkan** | Vulkan 1.3 implementation of Graphics: device selection, swapchain, frames in flight, VMA memory, shaderc + SPIR-V reflection, pipelines and caches, GPU timing. See [Vulkan migration](../graphics/vulkan-migration.md) | Graphics, Silk.NET.Vulkan, Silk.NET.Shaderc, Vortice.VulkanMemoryAllocator |
| **Borealise.Engine.Platform** | Window and its Vulkan surface source, input state, frame loop (Silk.NET GLFW) | Core, Mathematics |
| **Borealise.Engine.ECS** | Entity storage, component pools, queries, systems | Core |
| **Borealise.Engine.Input** | Backend-free input state, keys, axes | Mathematics |
| **Borealise.Engine.Scenes** | GameObject/Component API, Transform hierarchy, lifecycle, Time/Input facades, scene serialization, sprite animation and tilemaps (see [animation](../engine/animation.md), [tilemaps](../engine/tilemaps.md)) | ECS, Input, Serialization |
| **Borealise.Engine.Runtime** | Project file, `EngineComponents` registry, GUID-based resource cache, prefab/text asset provider, scene renderer, standalone game loop; backend injected by the host | Assets, Graphics, Platform, Scenes, Scripting.Bindings |
| **Borealise.Engine.Bundles** | Content bundles (`.brlsbundle`): format, policy and checks for untrusted content loaded at run time. See [content bundles](content-bundles.md) | Borealise.Engine.IO, Borealise.Engine.Serialization |
| **Borealise.Engine.IO** | Virtual file system (mounts, priorities, trust, thread-safe), physical/memory/package providers, the `.brlspack` format: chunked, compressed (Zstandard, LZ4), AES-256-GCM encrypted, ECDSA-signed packages. See [virtual file system](virtual-filesystem.md) | ZstdSharp.Port, K4os.Compression.LZ4 (no engine references) |
| **Borealise.Engine.Assets** | GUID database, sidecar metas, importers (scripts are compiled on import for diagnostics), import cache, dependencies, safe asset paths; reads asset data through the virtual file system (Borealise.Engine.IO) | IO, Serialization, Graphics (image decoding), Scripting.Missions (API declarations) |
| **Borealise.Engine.Assets.Models** | Model importer: FBX via Assimp (Silk.NET.Assimp, BSD-3), glTF/GLB via SharpGLTF (MIT), into model artifacts. Edit-time only: editor, Player and build; never in exported games (enforced). See [models](../engine/models.md) | Assets, Silk.NET.Assimp, SharpGLTF.Core |
| **Borealise.Engine.Scripting** | `.brlss` lexer, parser, AST, semantic checks, compiler, bytecode format and verifier, coroutine VM, debugger hooks | nothing (enforced) |
| **Borealise.Engine.Scripting.Missions** | Standard API declarations, mission/objective lifecycle, save data with schema version | Scripting, Serialization; never Scenes/Graphics (enforced) |
| **Borealise.Engine.Scripting.Bindings** | `MissionRunner` component, scene API implementation (player, entity, marker, scene, dialogue, input) | Scenes, Scripting.Missions |
| **Borealise.Engine.Physics3D** | Rigidbody, Box/Sphere/Capsule colliders, collision and trigger callbacks, ray casts, per-scene BepuPhysics v2 simulation (Apache-2.0, pure C#). See [physics 3D](../engine/physics3d.md) | Scenes, BepuPhysics; never Graphics, Platform, Assets or Physics2D (enforced) |
| **Borealise.Engine.Physics2D** | Rigidbody2D, Box/Circle/Tilemap colliders, collision and trigger callbacks, ray casts, per-scene Box2D world (Box2D.NET, MIT). See [physics](../engine/physics2d.md) | Scenes, Box2D.NET; never Graphics, Platform or Assets (enforced) |
| **Borealise.Engine.Terrain** | TerrainHeaven port: roads, intersections, rivers, terrain cuts, stairs, fences, adaptive terrain mesher, foliage and prop stores, project JSON. Pure geometry. See [terrain](../engine/terrain.md) | Mathematics, Clipper2 (BSL), Newtonsoft.Json |
| **Borealise.Engine.Terrain.Components** | `WorldTerrain`: a `.brlsterrain` world on a GameObject, its collision triangles (`IMeshDataSource`), and its drawing in the 3D pass (splat shader, foliage, props). See [terrain](../engine/terrain.md) | World3D.Rendering, Physics3D, Terrain |
| **Borealise.Engine.World2D** | The 2D world's components: sprites, sprite animation, tilemaps, 2D lights. See [modules](../engine/modules.md) | Scenes |
| **Borealise.Engine.World2D.Rendering** | The world.2d module: the sprite pass (sprites, tilemaps, 2D lighting) | World2D, Runtime |
| **Borealise.Engine.World3D** | The 3D world's components: meshes, lights, environment, model animation, and their scene services | Scenes |
| **Borealise.Engine.World3D.Rendering** | The world.3d module: 3D renderer, meshes, skinning, lighting and shadows, mesh shaders, model artifacts and cache, model instantiation, the 3D pass | World3D, Runtime |
| **Borealise.Engine.Audio.Voice** | Voice chat building blocks: Opus `VoiceEncoder`/`VoiceDecoder` (Concentus, FEC), `VoiceJitterBuffer`/`VoiceReceiver` (reordering, loss, adaptive 40-120 ms delay), `VoiceActivity`, `VoiceFramer`. See [voice](../engine/voice.md) | Concentus only; no device, no transport |
| **Borealise.Engine.Audio** | Audio device abstraction, WAV/Ogg/MP3 decoding, AudioSource/AudioListener, per-scene AudioSystem, silent device. See [audio](../engine/audio.md) | Scenes, NVorbis, NLayer; never OpenAL (enforced) |
| **Borealise.Engine.Audio.OpenAL** | OpenAL Soft backend, chosen by hosts | Audio, Silk.NET.OpenAL |
| **Borealise.Engine.Galaxy** | Client/server networking: a from-scratch reliable-UDP transport with an encrypted, authenticated wire protocol (ECDH + AES-GCM) and a byte message API. See [networking](networking.md) | Microsoft.Extensions.Logging only; never Graphics, Platform or Assets (headless) |
| **Borealise.Engine.Galaxy.Server** | `GameServer`: a headless dedicated-server framework over Galaxy — a fixed-rate loop with lifecycle and message hooks, each guarded so one bad client cannot crash the server. See [networking](networking.md) | Galaxy |
| **Borealise.Engine.Galaxy.Replication** | Scene state replication: NetworkObject/NetworkTransform, server-authoritative spawn/despawn and snapshots, client-side interpolation; NetworkClient/NetworkServer driver components. See [networking](networking.md) | Scenes, Galaxy |
| **Borealise.Engine.Galaxy.WebSockets** | `WebSocketConnection`: a text WebSocket client for live backend updates (reconnects with backoff, keep-alive pings, message size limit, events on the game thread). See [WebSocket client](../engine/websockets.md) | Newtonsoft.Json only; never Scenes, Graphics or Platform (headless) |
| **Borealise.Engine.Security** | `LocalProtection`: small secrets a game keeps on the player's machine (session tokens) encrypted for the current Windows user (DPAPI, per-purpose entropy). See [local data protection](../engine/local-protection.md) | System.Security.Cryptography.ProtectedData only; no engine references |
| **Borealise.Engine.Http** | `HttpApi`: an Axios-style HTTP client for web APIs (base URL and defaults, JSON via Newtonsoft, interceptors, timeouts, response size limit, failures as results). See [HTTP client](../engine/http.md) | Newtonsoft.Json only; never Scenes, Graphics or Platform (headless) |
| **Borealise.Engine.GameAssemblies** | Collectible load contexts for game code, component discovery and registration, unload support (reflection cache release) | Scenes |
| **Borealise.Engine.GameHost** | Executable of exported games: resolves `Dependencies/`, verifies the signed manifest, mounts the signed, encrypted content packages, loads game code from them; never compiles | Runtime, GameAssemblies, Graphics.Vulkan |
| **Borealise.Engine.Build** (Tooling) | C# script compilation, build profiles, content compilation, host publishing, package validation, templates. See [building](../build-system/building.md) | GameAssemblies, Runtime, Versioning |
| **Borealise.Engine.Versioning** (Tooling) | The engine version generator: `eng/version.json`, Git metadata, build numbers, version sessions for MSBuild. See [engine versioning](versioning.md) | Newtonsoft.Json only: it runs before the engine is built |
| **Borealise.Engine.CLI** (Tooling, `brls`) | Commands `new`, `editor`, `run`, `build`, `validate`; argument parsing and reporting only | Build, Graphics.Vulkan |
| **Borealise.Engine.Player** (Tooling) | Development runner: compile scripts if stale, load, run any project | Build, Graphics.Vulkan |
| **Borealise.Engine.Editor.Services** | Session, selection, Play Mode, inspection, picking, gizmo math (no ImGui) | Runtime |
| **Borealise.Engine.Editor** | The editor: an Avalonia shell (menus, docks, Properties, Structure, the script, UI and animator editors) around the engine's view. See [internals](../editor/internals.md) | Editor.Services, Editor.Extensions, the backends, Avalonia, ImGui.NET (classic workspace) |
| **Borealise.Engine.Editor.Extensions** | The API a project extends the editor with. See [editor extensions](../editor/extensions.md) | Scenes, Bundles; no ImGui |
| **Borealise.Engine.UI** | Game UI: elements, layout, widgets, styling, themes, `.brlsui` layouts and `UIDocument`. See [game UI](../ui/ui-system.md) | Graphics, Input, Runtime, Reactivity |
| **Borealise.Engine.Graphics.WebGL** | The 2D and 3D device for WebGL 2 and OpenGL 3.3: records commands an executor runs. See [WebGL](../graphics/webgl.md) | Graphics |
| **Borealise.Engine.Graphics.OpenGL** | That device on a desktop GL 3.3 or OpenGL ES 3.0 context, for hardware without Vulkan 1.3. See [rendering](../graphics/rendering.md) | Graphics.WebGL |
| **Borealise.Engine.Graphics.Vulkan.ShaderCompiler** | GLSL to SPIR-V for the editor, Player, build and tests; never shipped with a game | Graphics.Vulkan |
| **Borealise.Engine.Platform.Web** and **Borealise.Engine.WebHost** | The browser's window, input and frame loop, and the host of a game exported to the web. See [web platform](../engine/web-platform.md) | Platform; WebHost: Runtime and the 2D modules |
| **Borealise.Engine.GameHost.Android** | The host of a game exported to Android. See [Android export](../build-system/android-export.md) | Runtime, GameAssemblies, Graphics.Vulkan, Graphics.OpenGL |
| **Borealise.Engine.Particles**, **.Particles2D**, **.Particles3D** | Particle systems, and drawing them in either world. See [particles](../engine/particles.md) | Scenes; World2D.Rendering or World3D.Rendering |
| **Borealise.Engine.Browser** and **.Browser.\*** | The embedded Chromium: its own process, the protocol to it, and pages on sprites and meshes. See [embedded browser](embedded-browser.md) | Runtime; World2D or World3D |
| **Borealise.Engine.Diagnostics** and **Borealise.Engine.DebugUI** | Metrics, budgets and debug drawing; the ImGui overlay in Debug builds. See [diagnostics](../engine/diagnostics.md) | Core, Mathematics; DebugUI: Runtime, ImGui.NET |
| **Borealise.Engine.CrashReporting** and **Borealise.Engine.CrashHandler** | Crash reports and the program that shows them. See [crash reporting](../engine/crash-reporting.md) | no engine project; CrashHandler: CrashReporting |
| **Borealise.Engine.Discord** and **Borealise.Engine.Discord.Sdk** | Rich Presence, invitations and friends. See [Discord](../engine/discord.md) | Scenes; Discord.Sdk: nothing |
| **Borealise.Engine.Scripting.Cil** | Sandboxed C#: a CIL interpreter for untrusted code. See [sandboxed C#](../scripting/sandboxed-csharp.md) | no engine project |
| **Borealise.Engine.Sdk** | The NuGet package game scripts compile against | bundles the engine's assemblies |
| **Borealise.Engine.Obfuscation** (Tooling) | `brls build --obfuscate`. See [obfuscation](obfuscation.md) | no engine project |
| **Borealise.Engine.BuildServer** (Tooling) | Builds a game on its own machine when its repository changes. See [build server](../build-system/build-server.md) | no engine project |

Deviations from the original proposal, and why:

- **Windowing lives in `Platform`; device-level input state is its own small `Input` project.** The GLFW bridge stays in Platform, while `InputState`/`Key` are backend-free so the gameplay `Input` facade in Scenes needs no window dependency.
- **`Scene` project is named `Borealise.Engine.Scenes`.** A project named `Borealise.Engine.Scene` makes tooling generate the namespace `Borealise.Engine.Scene`, which collides with the `Borealise.Engine.Scene` type for every consumer.
- **Scripting.Language/Compiler/VM start as one project** with folders. The editor reuses the compiler through its public API; the VM's isolation from graphics is enforced by the architecture tests, not by assembly count. Split later if build times or ownership require it.
- **Editor is two projects, not nine.** `Editor.Services` (UI-free, tested) and the `Editor` exe with panels as folders; the proposed per-panel projects would all share the same services.
- **Packaging, asset compilation and templates live in `Borealise.Engine.Build`, not in separate `Packaging`/`AssetCompiler`/`ProjectTemplates` projects.** They are separate classes (`GamePackager`, `ContentCompiler`, `BuildValidator`, `ProjectTemplates`, with `GameBuilder` orchestrating), but they share the same dependencies and are only used by tooling.
- **Exported games use `Dependencies/Managed`, `Dependencies/Native` and `Dependencies/Runtime`, plus `.brlspack` content packages in `<Game>_Data/` (globals, engine-generated default resources, one per level, shared assets, resources).** The runtime folder keeps the layout hostfxr requires (`host/fxr`, `shared/Microsoft.NETCore.App`), so it cannot be merged into Managed/Native. See [building](../build-system/building.md#output-layout).
- **No separate `Resources` project.** Resource lifetime belongs with Graphics and Assets.
- The architecture tests already contain rules for the original names (`Windowing`, `Input`, `Scripting.VM`, ...) so the boundary is protected whichever split is chosen.

## Dependency rules (enforced)

1. No project reference cycles.
2. Core, Mathematics and Reactivity reference no projects and no packages.
3. Engine projects never reference Editor or Tooling projects (transitively).
4. Tooling never references Editor.
5. Only Editor projects reference ImGui packages (transitively).
6. Only platform backends reference Silk.NET (or Vortice) packages directly.
7. Graphics never references Graphics.Vulkan; Runtime never references Graphics.Vulkan directly (backend chosen at the host).
   Graphics and Platform never reference each other, and Graphics.Vulkan never references Platform; the host wires them.
   Scenes never references Graphics or Platform; ECS never references Scenes; Input depends only on Mathematics.
8. Scripting projects, Physics2D and Physics3D never reference Graphics, Graphics.Vulkan or ImGui.

## Key decisions

| Decision | Choice | Reason |
|---|---|---|
| Coordinate system | Right-handed, +X right, +Y up, +Z towards viewer | 2D world is Y-up; the Vulkan device flips its viewport so clip space stays y-up |
| Matrix convention | Column vectors (`v' = M * v`), column-major storage | Same memory layout as a GLSL `mat4` in a std140 uniform block: copied as is |
| Angles | Degrees in gameplay APIs, radians in `Mathf` trig | Designer-friendly, matches common engine conventions |
| Math struct equality | Exact `==`; `Approximately` for tolerance | Keeps `Equals`/`GetHashCode` consistent |
| JSON polymorphism | Never `TypeNameHandling`; explicit registries | Project files are untrusted input |
| Logging | MEL abstractions + engine `InMemoryLoggerProvider` | Standard structured logging; ring buffer feeds the editor console |
| Time | `GameClock` takes measured elapsed time; `FixedTimestep` with backlog cap | Deterministic and testable; no hidden system-timer reads |
| GPU API | Vulkan 1.3 core (dynamic rendering, synchronization2; push descriptors on 1.4, per-frame descriptor sets otherwise), single graphics thread, 2 frames in flight. OpenGL 3.3 / WebGL 2 is the fallback for older hardware and the browser | Explicit memory, synchronization and validation; modern drivers and tools. See [rendering](../graphics/rendering.md) and [Vulkan migration](../graphics/vulkan-migration.md) |
| Resource lifetime | Explicit `Dispose`, tracker per device, no finalizers | GPU objects are destroyed on the graphics thread after the GPU is done with them (deferred destruction); leaks are reported, not hidden |
| Input | Engine-owned `Key` enum mapped by name from Silk.NET | Gameplay code never sees backend types |
| Hybrid ECS | GameObjects are entities; object components live in world pools by concrete type; one component per type per object | Systems query scripts and data alike; see [scenes](../engine/scenes-and-runtime.md) |
| Gameplay facades | `Time`/`Input`/`SceneManager` statics backed by a thread-static current scene | Unity-like ergonomics without cross-scene global state |
| Script exceptions | Logged with context, frame continues | One broken script does not take down the game |
| Editor rendering | The Avalonia shell hosts the engine's view as a native child window; ImGui (debug overlay, classic workspace) is drawn through `IGraphicsDevice` | The scene is drawn by the engine itself, and ImGui needs no renderer of its own |
| Play Mode | Copy made by serialize/deserialize; edit scene never runs | Identical to what a build loads; Stop needs no restore logic. See [editor](../editor/editor.md) |
| Asset identity | Sidecar `.meta` with GUID; references are `"asset:<guid>"` | Renames/moves never break references; metas are diffable and merge-friendly. See [assets](../engine/assets.md) |
| Scenes vs assets | Scenes depend only on `IAssetLookup` (Serialization); `Assets` does not know about scenes | Asset database stays usable by tooling without the gameplay model |
| Prefabs | Copies remember their prefab; what one of them changed stays when the prefab changes | Safe to edit in either place. See [prefabs](../engine/assets.md#prefabs) |
| C# game code | Separate class library compiled with `dotnet build`, loaded from bytes into a collectible ALC; host assemblies always shared | Real C# tooling and debugging; no file locks; game code cannot shadow the engine. See [C# scripting](../engine/csharp-scripting.md) |
| Hot reload | Serialize scene, swap types, deserialize, unload, verify collection | Same path as save/load, so anything that persists survives reload |
| Game export | Publish the engine's `GameHost` renamed to the game, with a private runtime found app-relative; dependencies resolved by the host from `Dependencies/`; content, bytecode and C# game code in chunked, compressed, AES-GCM encrypted, signed `.brlspack` packages behind a virtual file system; signed manifest; staged, validated, then swapped in | One tested host for every game; no installed .NET; asset GUIDs unchanged; tampering detected; a failed build never destroys the last good one |

## Technical risks

| Risk | Impact | Mitigation |
|---|---|---|
| ImGui.NET (1.91.6.1) is updated infrequently | Docking API or native binary gaps | Docking works; DockBuilder (not wrapped) is bound via P/Invoke to cimgui. Hexa.NET.ImGui remains the fallback; ImGui is used only by the debug overlay and the classic workspace |
| Silk.NET 2.x vs 3.0 transition | API churn | Pinned 2.23.0; Silk types do not appear in Graphics or gameplay-facing input APIs |
| Newtonsoft.Json static reflection caches | Pin unloaded game code | Per-operation contract resolvers plus `ReflectionCacheCleaner` clearing Newtonsoft's internal stores on unload; tests verify collection and fail if Newtonsoft internals change |
| Native deps in self-contained publish | GLFW/OpenAL natives not always copied | The validator checks every deps.json asset plus required natives (`glfw3.dll`, `soft_oal.dll`, `shaderc_shared.dll`, `vma.dll`), and a build test launches the exported game |
| Physics scope | Custom solver is a large effort | Box2D.NET (MIT, pure C# Box2D v3) behind engine components; its process-wide world table is guarded and worlds are freed on scene unload |
| GPU integration tests | CI agents may lack a Vulkan 1.3 GPU or the validation layer | Tests use a headless device and skip without a GPU; selection, reflection and linking are unit-tested without one. Validation runs whenever the layer is installed |
| Vulkan validation layer availability | Not installed with drivers; only with the LunarG SDK | Optional at run time; development machines install the SDK (1.4.363.1 at migration time) |
