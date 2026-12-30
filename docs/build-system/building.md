# Building and Exporting Games

The `brls` command creates, validates, runs and exports projects. It is independent of the editor: it never
references editor code and only starts the editor as a separate process for `brls editor`.

```bash
scripts\brls.cmd new MyGame --template basic-2d     # or --profile 2d|3d; or: dotnet run --project src/Tooling/Borealise.Engine.CLI -- new ...
scripts\brls.cmd run MyGame
scripts\brls.cmd editor MyGame
scripts\brls.cmd validate MyGame
scripts\brls.cmd build MyGame --target win-x64 --configuration release
scripts\brls.cmd validate MyGame/Builds/release --run
```

`<project>` is a `.brlsproj` file or the folder that contains one. Add `scripts/` to `PATH` to type `brls` anywhere.
Exit codes are 0 for success, 1 when there are errors, 64 for usage errors and 130 for Ctrl+C.

| Command | What it does |
|---|---|
| `new <Name> [--template id] [--path dir]` | Copies a template from `templates/` into `<dir>/<Name>`, writes a `.sln`, and checks that the new project loads. `--list` shows templates. |
| `sln <project>` | Writes (or rewrites) a Visual Studio solution for the project, so it opens from a double-click. |
| `run <project> [--frames N] [--screenshot f] [--wait-for-debugger]` | Plays the project from its sources. Same as `Borealise.Engine.Player`: stale C# scripts are compiled first. |
| `editor <project> [--frames N]` | Starts the editor from the engine sources and waits for it to close. |
| `validate <project>` | Runs every check a build runs (project, profiles, C# scripts, imports, strict `.brlss` compile, scenes, prefabs, references) and writes nothing. |
| `validate <exported game> [--run [N]]` | Checks an exported game (see [Validation](#validation)). `--run` also starts it for N frames (default 120). This needs a GPU. |
| `build <project> [--profile p] [--configuration c] [--target t] [--output dir] [--signing-key key.pem] [--run [N]]` | Exports a standalone game. |
| `package build <project> [--profile p] [--output dir]` | Builds only the content packages and their signed manifest (`Builds/<profile>-packages`). |
| `package inspect <file.brlspack> [--project p] [--entries]` | Header, signature, encryption, contents and sizes of a package. Contents need the key: the project's (`--project`) or that of the game the package sits in. |
| `package verify <file.brlspack \| exported game> [--project p] [--trust key.pem]` | Checks signatures and every chunk; for a game folder, runs the full validation. |
| `package analyze <project> [--profile p]` | What each package of a build would hold: sizes before compression, duplicate content, stripped assets. |
| `package extract <file.brlspack> --output dir [--project p]` | Developer tool: writes a package's files to a folder. The result is not a project and cannot be opened as one. |
| `package keys <project> [--rotate] [--new-signing-key file.pem]` | Shows the encryption key id and signing keys; rotates the encryption key; creates a release signing key (outside the project). |
| `package bundle <project> --root Assets/....prefab --kind K --name N [--provided folders] [--allow types] [--output dir]` | Packages a prefab and what it references as a content bundle (no code), for games that load user-made content at run time; `--provided` folders are referenced, not packaged; `--allow` adds asset types the game's policy accepts (`CilAssembly`). See [content bundles](../architecture/content-bundles.md). |
| `package dlc <project> --folder Assets/... --name N [--output dir] [--separate-key]` | Packages one folder's assets as DLC for `<Game>_Data/DLC`, signed and encrypted; `--separate-key` gives it its own key for a server. A `content.dlcCode` project of that name is built and packaged as its C# code (compiled into ahead-of-time games instead; see [extra content](../architecture/virtual-filesystem.md#mods-and-extra-content)). |
| `package benchmark <exported game> [--project p] [--no-repack]` | Read times from the packages against the same files on disk, per asset type, and each compression profile. |

## Templates

| Id | Contents |
|---|---|
| `empty-2d` | 2D: a camera in an empty scene. |
| `empty-app` | App: a text and a button, no world ([apps](../engine/apps.md)). |
| `tasks-app` | App: a finished to-do app. |
| `empty-3d` | 3D: a perspective camera, a directional light and ambient light. |
| `basic-2d` | 2D: a player moved by a C# component, a goal sprite, and a `.brlss` mission that completes when the player reaches the goal. |
| `platformer-2d`, `arena-2d`, `rpg-2d`, `together-2d`, `blocks-2d`, `marble-3d`, `island-3d` | Finished games to take apart ([getting started](../getting-started.md#a-finished-game-in-the-first-minute)). |

A template is a folder with a `template.json` file (`id`, `name`, `description`, `profile`). Two kinds of tokens are replaced:

- In file names: `__Name__` and `__Identifier__`.
- In text files: `{{Name}}` and `{{Identifier}}`.

The C# scripts project of `basic-2d` references the engine's gameplay assemblies (`src/Sdk/GameplayReferences.props`, the set `Borealise.Engine.Sdk` bundles) through `$(BrlsEngineRoot)`, so a project can live anywhere on disk. That property and `$(BrlsEngineVersion)` come from `Library/Engine.props`, which the editor and `brls` write on each computer.

## Visual Studio and the engine SDK

A game's C# is a normal .NET project. `brls new` writes a `.sln`, so the project opens in Visual Studio (or Rider, or
VS Code) from a double-click; `brls sln <project>` writes one for an existing project. The engine assemblies ship
with XML documentation, so the IDE shows IntelliSense tooltips for the engine API.

Inside this repository, a project's scripts reference the engine's gameplay `.csproj` files directly (through
`$(BrlsEngineRoot)`), which always matches the engine the host is built from. For a game developed against a **released**
engine (no source checkout), the engine also publishes **`Borealise.Engine.Sdk`** — its non-backend assemblies and their docs
bundled as a NuGet package, versioned as the engine (`MAJOR.DDMM.PATCH`) and refreshed into the local feed
`artifacts/nuget` on every build. A game references it compile-only (`ExcludeAssets="runtime"`); the game host provides
the engine at run time. The package includes the gameplay API of every module — including networking
([`Borealise.Engine.Galaxy`](../architecture/networking.md) and its `NetworkClient`/`NetworkObject` components) — and
discovers the assemblies to bundle automatically: it references every engine project and removes only the backend, host,
rendering and dev-tool ones, so a new gameplay module is picked up without editing the SDK (an architecture test guards
that nothing backend leaks in and nothing gameplay is left out).

## Build profiles

Profiles live in the `.brlsproj` file; **Edit > Project Settings > Builds** edits them. A project without profiles gets `debug` and `release` for the system you build on
(Windows or Linux), and a release for the other one: `linux` on Windows, `windows` on Linux.

```json
"buildProfiles": [
  { "name": "debug",   "configuration": "Debug",   "target": "win-x64" },
  { "name": "release", "configuration": "Release", "target": "win-x64",
    "executableName": "MyGame", "outputDirectory": "Builds/release", "console": false }
]
```

| Field | Default | Meaning |
|---|---|---|
| `name` | required | Unique. Letters, digits, `_ - .` |
| `configuration` | `Release` | `Debug` or `Release` |
| `target` | `win-x64` | .NET runtime identifier: `win-x64`, `linux-x64` (see [Linux](#linux)), `browser-wasm` (`web` for short) for 2D games in a web page, see [web export](web-export.md), or `android` for an APK, see [Android export](android-export.md). |
| `outputDirectory` | `Builds/<name>` | Relative to the project. It may not escape the project folder. |
| `executableName` | the project name without spaces or symbols | It must differ from the C# scripts assembly name. |
| `console` | true for Debug, false for Release | Shows a console window with the log. |
| `compression` | `balanced` | Package compression: `none`, `fast` (LZ4), `balanced` (Zstandard 9), `small` (Zstandard 19). See [compression](../architecture/virtual-filesystem.md#4-compression). |
| `compressionByExtension` | none | Per file type, e.g. `{ ".wav": "fast" }`. Already-compressed types (PNG, Ogg, ...) are stored as is. |
| `encrypt` | true | Encrypt the packages. Off writes plain packages (still signed and verified), e.g. to inspect a debug build. |

How the profile is chosen:

1. `--profile` picks a profile by name.
2. Otherwise `--configuration` picks the first profile with that configuration. If there is none, a profile is made for it.
3. Otherwise the `release` profile is used.

After that, `--configuration` and `--target` override the chosen profile's values.

### Quick builds

`brls build --quick` and **Quick build** in Build Settings make a build to try, not to give away: packed fast, without ReadyToRun code (it starts slower), always into `Builds/quick`.

## What a build does

The steps run in this order. Every step reports diagnostics as `file(line,col): error CODE: message`, and the build stops at the first step with errors.

1. **Project.** Loads and validates the project file and its profiles, then checks the output folder.
   The build refuses output folders that overlap the project, `Assets` or `Library`. It also refuses non-empty folders that do not contain a previous build, so a typo in `--output` cannot delete your files.
   It also loads the content key from `Settings/content.key` and the signing key (see [Packages, encryption and signing](#packages-encryption-and-signing)).
   Then it allocates the build's engine version, `MAJOR.DDMM.PATCH.BUILD` with the next build number, into `Library/Build/<profile>/Version`. Every engine assembly it publishes, the packages, the manifest and the report carry that version and its build id (see [engine versioning](../architecture/versioning.md)). Errors are `BRLB120` (invalid `eng/version.json` or override) and warning `BRLB121` (no Git metadata: PATCH 0, marked).
2. **C# scripts.** `dotnet build -c <configuration>` into `Library/Build/<profile>/Scripts`. The compiled components are loaded so that scenes can be checked against them, then unloaded.
3. **Content** (`ContentCompiler`). Asset files that have no `.meta` yet (for example, added with the file explorer) get one, as they would in the editor, with warning `BRLB209`: commit it. 3D models are imported into `Library/Artifacts` (`BRLB220` import errors, `BRLB221` warnings); the game ships each model's artifact instead of its source file (`BRLB222` when a model has none). Then assets are opened **read-only**:
   - Every importer runs: images are decoded, JSON is parsed, and so on.
   - Every `.brlss` script is compiled strictly against the full runtime API. In the editor an unknown API function is only a warning; in a build it is an error (`BRL3014`), because the game would fail to link.
   - Every scene and prefab is loaded with the game's components.
   - Every asset reference must point to an asset in the project.
   - [Usage analysis](../engine/modules.md#usage-analysis) decides which assets ship (reachable from the startup scene, project settings, names in code, and `"alwaysInclude"`) and which Auto modules the game needs. Unused assets are left out and counted in the log; unreferenced scenes, prefabs and audio are reported as warning `BRLB223`.
   - The shipped assets are written into signed, encrypted `.brlspack` packages: the asset index (GUID, path, type and import settings of every shipped asset, so GUID references stay valid), the assets (each with its GUID and dependencies), bytecode per script GUID, and `RuntimeConfig.json`: the project's settings without development-only ones (`scripts`, `buildProfiles`), with every optional module listed as on or off as the build resolved them, marked as a runtime configuration so it is never taken for a project.
4. **Host** (`GamePackager`). Runs `dotnet publish` on `src/Engine/Borealise.Engine.GameHost` for the profile's RID with `--artifacts-path Library/Build/<profile>/artifacts`, which keeps builds separate from each other and from the engine's own `bin`/`obj`.
   - The host is renamed to the game (`-p:BrlsGameName`) and carries the package key, masked (`-p:BrlsPackageKey`), and the public key packages and manifest must be signed with (`-p:BrlsVerificationKey`). Release builds ship no `.pdb` files.
   - The in-game debug UI is the `devtools` module (`-p:BrlsDevTools=true`: `Borealise.Engine.DebugUI`, ImGui.NET, `cimgui.dll`). The project switch `"modules": { "devtools": true | false }` decides; without one, Debug builds include it and Release builds do not. `diagnostics.includeInRelease` from older projects is read as `"devtools": true` and saved as the switch. The manifest records `devTools`, and validation fails with BRLB508 if debug UI files appear in a build without it. See [Runtime diagnostics](../engine/diagnostics.md#build-modes).
   - The host is built with the game's modules only: the build generates `ModuleBootstrap.g.cs` and `.g.props` from the resolved modules and passes them as `-p:BrlsBootstrap` (see [Generated bootstrap](../engine/modules.md#generated-bootstrap)).
   - Publishing also copies a private .NET runtime from the runtime pack into `Dependencies/Runtime`.
   - The crash handler, `BRLSCrashHandler.exe`, is published next to the game: framework-dependent on the private runtime for JIT builds, compiled ahead of time for AOT builds (see [Crash reporting](../engine/crash-reporting.md)). `BRLB405` when that fails.
   - With the `browser` module, `BRLSBrowserHost.exe` is published next to the game on its private runtime (AOT games get a `Dependencies/Runtime` for it: CefSharp needs CoreCLR), CefSharp into `Dependencies/Managed` and CEF with CefSharp's C++/CLI assemblies into `Dependencies/Native/Chromium`, with the `en-US` locale only and the CEF and CefSharp licenses; `build-report.json` gets a `browser` section with the bytes it added. `BRLB406` when that fails. See [Embedded browser](../engine/browser.md#exports).
   - The packager then moves every other managed assembly to `Dependencies/Managed` and every native library to `Dependencies/Native`, and removes `deps.json`.
   - **Framework pruning** (`FrameworkPruner`, on unless the build profile sets `"pruneFramework": false`): a runtime-pack assembly stays when the host, a shipped dependency or the game's C# code references it, directly or through other assemblies. Through a type-forwarding facade (`netstandard`, `mscorlib`) only the assemblies of the forwarded types actually named count. Whole files only, no IL trimming. The runtime itself, `createdump` and the DAC (crash dumps) and the assemblies CoreLib loads by name stay; the alternative GCs and natives whose assembly went are removed. The framework `deps.json` is rewritten to list exactly what remains. Games that load framework assemblies by name at run time turn it off.
   - Desktop games: the game's C# is merged into the executable's assembly, `<Game>.dll`, after obfuscation
     (`GameCodeMerge`, with ILRepack): its scripts assembly and the .NET libraries it references, itself or through them, that the host
     does not ship (not the rest of what the scripts build output holds, such as engine modules it does not use). The game's types keep their namespaces, the host registers their components from itself, the merged
     assembly takes the scripts assembly's version, and the manifest says `scriptsInExecutable`. The code is then an ordinary file of the game folder (signed in the manifest, not
     encrypted): obfuscate a release that should be hard to read. A merge failure is an error (BRLB413).
   - Games with DLC code (`content.dlcCode`, built against the game's own assembly name) and Android games keep their
     C# assemblies in the globals package under `Scripts/`, except assemblies the host already ships, because the
     host's copy is always used at run time.
   - **Native code** (`ReadyToRunCode`, Release builds for Windows and Linux with the JIT backend, unless the build
     profile sets `"readyToRun": false`): the assemblies of the finished game get ReadyToRun code next to their IL, so
     little is compiled while the game starts. It runs after the merge and before the manifest, which signs the files
     as they ship. The compiler is the SDK's own, a NuGet package (`microsoft.netcore.app.crossgen2`) restored like the
     private runtime. When it cannot be fetched or fails, the game ships as IL and starts slower (warning BRLB415).
   - The packages are completed: index, signature, header.
5. **Manifest.** Writes `<Game>_Data/package.json`: name, profile, configuration, target, engine version, build id, the game's modules, the scripts assembly, each package's GUID and header hash, and the size and SHA-256 of every other file; and its signature, `package.sig`.
6. **Validation** (`BuildValidator`). Validates the staged game (see [Validation](#validation)).
7. **Output.** The previous build is first moved aside in one step, which fails cleanly if a file in it is in use (the game is running, or a terminal is open in the folder). Then the staged game is moved in, and the previous build is deleted. If anything fails, the previous build is put back.
8. **Report.** Writes `<output>.build-report.json` next to the game folder (see [Build report](#build-report)).
9. **Test run** (`--run [N]`, optional). Starts the exported game for N frames. The game must exit with code 0.

## Output layout

```text
Builds/release/
├── MyGame.exe                   apphost; double-click to play
├── MyGame.dll                   the game host (Borealise.Engine.GameHost renamed); carries the masked package key and the public signing key
├── MyGame.runtimeconfig.json
├── Dependencies/
│   ├── Managed/                 Borealise.Engine.*.dll, Newtonsoft.Json, Silk.NET.*, StbImage*, Microsoft.Extensions.*
│   ├── Native/                  glfw3.dll, soft_oal.dll (OpenAL Soft, LGPL), vma.dll
│   └── Runtime/                 private .NET runtime
│       ├── host/fxr/<version>/hostfxr.dll
│       └── shared/Microsoft.NETCore.App/<version>/   coreclr.dll, System.*.dll, ...
├── MyGame_Data/
│   ├── globals.brlspack          runtime configuration, asset index, C# game code (+ .pdb in Debug)
│   ├── defaultresources.brlspack engine-generated: precompiled SPIR-V of every shader the game uses
│   ├── level0.brlspack           the startup scene and the assets only it uses
│   ├── level1.brlspack ...       one per further scene, in path order
│   ├── sharedassets.brlspack     assets used by two or more scenes (only when there are any)
│   ├── resources.brlspack        assets no scene references: loaded by path/GUID at run time (only when there are any)
│   ├── package.json              build manifest: build id, packages (file, kind, entries, GUID, header hash), hash of every other file
│   └── package.sig               signature of package.json
└── Logs/game.log                written at run time
```

How each part is found at run time:

- **Runtime.** The apphost is built with `AppHostDotNetSearch=AppRelative` and `AppHostRelativeDotNet=Dependencies/Runtime`, so it only looks for .NET in `Dependencies/Runtime` and never uses a .NET installed on the machine. If that folder is removed, the game refuses to start. It does not fall back to an installed .NET.
- **Managed and native dependencies.** `Program.Main` in the host uses only the base class library. It first installs resolvers for `Dependencies/Managed` and `Dependencies/Native` (`HostLayout`), then calls into engine code.
  Native libraries in `Dependencies/Native` are loaded up front, because Silk.NET's GLFW loader probes fixed paths next to the executable and reuses an already loaded library.
- **Content.** The host reads `<its assembly name>_Data/package.json`, verifies its signature, and mounts every package it lists in its [virtual file system](../architecture/virtual-filesystem.md), refusing any package that is not the one listed. Renaming the `.exe` does not break the game. Reads go to whichever package holds the file, so engine code never needs to know the layout.
- **Not a project.** A build has no project file, `.meta` files or sources, and the editor and `brls` refuse to open it as a project ("... is an exported game (a game build), not an editable Borealise.Engine project").

A 2D game is about 80 MB, mostly the .NET runtime. Trimming is not enabled because component discovery and serialization use reflection.

## Scripting backends

`--scripting-backend jit|aot` (or `"scriptingBackend"` in a build profile) chooses how the game's C# runs:

- **`jit`** (default): IL assemblies on a private .NET runtime, as described above; the game's code is in `<Game>.dll`.
- **`aot`**: NativeAOT. One native executable holds the engine modules and the game's C#, with no .NET runtime and no IL; about 25-32 MB instead of about 82 MB for the samples. It needs the MSVC linker on the build machine. Game components are registered from generated code, and reflection-heavy assemblies are preserved whole. Hot reload does not apply.
- `il2cpp` is refused (BRLB111): Borealise.Engine has no IL-to-C++ backend, and Unity's IL2CPP cannot be reused.

See [IL2CPP and ahead-of-time compilation](../architecture/il2cpp-aot-pipeline.md).

## Build report

Every build writes `<output>.build-report.json` beside the game folder (it does not ship). `brls build analyze <project> [--profile p] [--configuration c] [--json file]` produces the same report without packaging: it compiles the C# scripts, analyses the content and resolves the modules exactly as a build does, and prints it as text.

| Field | Contents |
|---|---|
| `profile`, `buildProfile`, `configuration`, `target`, `engineVersion` | What was built |
| `engine` | The engine build: version, build id, timestamp, commit and dirty state, build host, CI, and the build context (configuration, target, profile, scripting and graphics backend, modules); see [engine versioning](../architecture/versioning.md) |
| `scriptingBackend` | `jit` (CoreCLR, IL assemblies); see [IL2CPP / AOT](../architecture/il2cpp-aot-pipeline.md) |
| `devTools` | Whether the in-game debug UI ships |
| `modules.enabled` | Each module with `inclusion` (`always`, `explicit`, `automatic`, `dependency`, `available`), reason and usage evidence |
| `modules.excluded` | Each module left out, with the reason |
| `assemblies`, `nativeLibraries` | Included files with size and owning module; files of excluded modules with the reason |
| `framework` | Pruning: assemblies kept, files and bytes removed; `trimming` is always `none` |
| `shaders` | Precompiled stages and their sources (built-in shaders, material paths) |
| `assets` | Shipped assets with size, owning module and what keeps them; stripped assets with size |
| `dynamicDependencies` | What the static analysis cannot see (`BRLB223` notes) |
| `sizes` | `total`, `framework`, `managed`, `native`, `content` in bytes (null for `analyze`) |
| `diagnostics` | Warnings and errors of the build |

## Content layout

Content is split over several packages, like the data folder of other engines, instead of one file holding everything. The build decides where each asset goes from the references its importer finds:

| Package | Contents | Rule |
|---|---|---|
| `globals` | Runtime configuration (`RuntimeConfig.json`), asset index, C# game code | Always; read first |
| `defaultresources` | SPIR-V of the built-in sprite shader and of every material's shader, compiled at build time | Generated by the engine, not authored. The game compiles no shaders at run time, logged as `Shader stages: N precompiled, 0 compiled at run time`. shaderc is only loaded if a shader is missing (for example one built by game code) |
| `levelN` | A scene plus every asset only that scene references, with the bytecode of its scripts | `level0` is the startup scene, then the other scenes in path order. References are followed transitively but stop at other scenes, so a door to the next level does not pull that level's assets in |
| `sharedassets` | Assets referenced by two or more scenes | Only when there are any |
| `resources` | Shipped assets no scene references: prefabs and scenes named in code or scripts, `alwaysInclude` assets | Only when there are any |

- **Index.** The asset index records each asset's package (`"package"`), and `brls validate` checks it against where the asset really is, and that each level holds exactly one scene (BRLB516). Scene and file names are only in the encrypted index, never in the plain-text manifest or package headers.
- **Unique entries.** Every file lives in exactly one package, and opening fails if two packages hold the same file.
- **Shader errors fail the build.** Every material's shader is compiled and linked as the device would (BRLB210). The engine's built-in shaders are precompiled too; one failing is reported as BRLB212 (a toolchain problem) instead of stopping the build tooling.
- **Older builds** (`.brlspak` archives, manifest schema 1) are refused with "built with an older Borealise.Engine; rebuild it".

## Packages, encryption and signing

The format, keys and limits are described in [Virtual file system and packages](../architecture/virtual-filesystem.md). In short:

- **Chunks.** Files are split into 64 KiB chunks, each compressed (profile `compression`), encrypted with AES-256-GCM and hashed on its own. Reading a file decodes only the chunks it touches; nothing is extracted to disk, and C# game code is loaded from bytes into its collectible load context. Identical files are stored once.
- **Integrity.** Every chunk hash is checked before decryption and decompression. Any modified byte is detected; a damaged header, index or wrong key stops the game with exit code 2, a damaged chunk fails when it is read, naming the files that use it. `brls validate` and `brls package verify` read every chunk.
- **Encryption key.** `Settings/content.key` (32 random bytes, hex), created by `brls new` or by the first build with warning `BRLB107`. **Commit it.** Each package derives its own data key from it, the package GUID and the build id. `brls package keys <project> --rotate` rotates it (the old key is kept as `.retired` for tools; shipped games are unaffected).
- **Signing key.** Packages and the manifest are signed with ECDSA P-256. Release builds should use your release key: `--signing-key key.pem` or `BRLS_SIGNING_KEY`; create one with `brls package keys <project> --new-signing-key <path outside the project>` and keep it private, backed up and out of version control. Without it, builds are signed with this machine's development key (`%LOCALAPPDATA%\Borealise.Engine\Keys`), and Release builds warn (BRLB114). The game carries only the public key and refuses anything not signed with it.

**What this protects, and what it does not:**

- **It does:** assets, scripts and C# game code, and their names, cannot be browsed, copied or swapped with normal tools; modified or replaced content is rejected; a build cannot be opened as a project.
- **It does not:** the key must ship inside the game, so the game can decrypt its own content. Anyone willing to reverse-engineer `MyGame.dll` can recover the key and decrypt everything, or capture assets from memory or the GPU. Signatures stop tampering only by people who cannot also patch the executable.
- **No real fix exists.** This is true of every game engine's asset encryption, and no client-side scheme can avoid it.
- **Keep secrets out of the game.** Never put secrets such as server credentials or API keys in game content or game code.

## Obfuscation

`brls build --obfuscate` renames the game's C# and encrypts its string literals so a build is harder to read.
JIT exports rename the component classes and remap their type ids in the shipped scenes; ahead-of-time exports
keep type names (the native bootstrap names them) and obfuscate strings and private members. Set a private seed
in `BRLS_OBFUSCATION_SEED`; pick `--obfuscate-scheme unicode` for look-alike glyph names. Like encryption above,
it raises the cost of reverse-engineering, it does not prevent it. See [obfuscation](../architecture/obfuscation.md).

## Running an exported game

- `MyGame.exe` runs the content in `MyGame_Data/`. It never compiles anything, and it needs neither the .NET SDK, an installed .NET runtime, nor the editor. The build tests run the game with no `dotnet` on `PATH`.
- `.brlss` scripts run from the build-time bytecode. Invalid bytecode disables that mission runner with an error ("rebuild the game"). It never falls back to the source.
- Optional arguments: `--frames N`, `--screenshot file.png`, `--gpu-validation`, `--profile report.txt` (see [profiling](../engine/profiling.md)).
- Exit codes:

  | Code | Meaning |
  |---|---|
  | 0 | OK |
  | 1 | GPU resources leaked |
  | 2 | Content missing, damaged or not decryptable |
  | 3 | The game's C# code failed to load |
  | 4 | No window or no graphics device (no display, no usable driver); the log says which. On Windows a window that cannot open is a crash instead: the crash window shows the reason |

- The log goes to the console (Debug builds) and to `Logs/game.log`. If that folder is not writable (a game installed in `/opt`), the file is `<local application data>/<Game>/Logs/game.log` instead, and a warning says so.

### Platform requirements

- Windows 10/11 x64.
- A GPU and driver with **Vulkan 1.3** (1.4 with push descriptors is used when present), or OpenGL 3.3 on older ones ([OpenGL fallback](../graphics/rendering.md#platform-requirements)). `vulkan-1.dll` (the loader) and the GPU driver come from the vendor; they are not packaged and cannot be. With neither the game logs the reason and exits with code 4.
- The rest is in `Dependencies/`: the .NET runtime, `glfw3.dll` and `vma.dll` (and `soft_oal.dll` when the game uses audio). The shader compiler (shaderc) does not: games run on SPIR-V precompiled at build time, and the validator rejects shaderc in a package (BRLB507). Without an audio device the game runs silently.
- Nothing has to be installed first. The NuGet packages' `glfw3.dll` and `soft_oal.dll` import Microsoft's C++ runtime (`vcruntime140.dll`, `vcruntime140_1.dll`, `msvcp140.dll`), which a fresh Windows does not have, so games get the official builds of the same versions that need none ([`Native/win-x64`](../../src/Engine/Borealise.Engine.GameHost/Native/win-x64/README.md)), whether they are exported on Windows or on Linux. `vma.dll`, `cimgui.dll` and Discord's library need none either.
- Why the engine does not simply ship Microsoft's files with every game: [their terms](https://learn.microsoft.com/en-us/visualstudio/releases/2022/redistribution) say "Distribution of the Visual C++ Runtime Redistributable package, merge modules, and individual binaries obtained from those pages is limited to licensed Visual Studio users and is subject to its license terms." Somebody who makes a game on Linux, or without Visual Studio, is none.
- The embedded browser (CefSharp) still imports that runtime, as may libraries of your own. The build then warns (BRLB414) and the game starts only where the [Visual C++ Redistributable](https://aka.ms/vs/17/release/vc_redist.x64.exe) is installed. If you have Visual Studio, set `BRLS_VC_RUNTIME` to its folder with the x64 files (`VC\Redist\MSVC\<version>\x64\Microsoft.VC143.CRT`) and the build ships them next to the libraries that need them.
- The released editor and `brls` for Windows carry these files for Assimp and CefSharp: they are our program, packed on a machine with Visual Studio (`scripts/Copy-VisualCppRuntime.ps1`).
- The driver's pipeline cache is kept in `%LOCALAPPDATA%\Borealise.Engine\GpuCache\<game>`.

## Validation

`BuildValidator` runs these checks after every build, and on demand with `brls validate <exported game>`:

| Code | Check |
|---|---|
| BRLB501/502 | `<Game>_Data/package.json` exists and loads (schema version 2; older and newer versions are rejected) |
| BRLB503 | `<exe>.exe`, `.dll` and `.runtimeconfig.json` are in the root |
| BRLB504 | The private runtime is complete: `hostfxr`, `hostpolicy`, `coreclr`, `System.Private.CoreLib` and the framework `deps.json` for the version in the runtime config |
| BRLB505 | Every assembly reference of the host and of `Dependencies/Managed` resolves to the private runtime or `Dependencies/Managed`; every shipped assembly is valid |
| BRLB506 | The native libraries of the game's modules are in `Dependencies/Native` (`glfw3.dll` and `vma.dll`; `soft_oal.dll` with audio; `cimgui.dll` with dev tools). Builds without a module list need all of them |
| BRLB507 | No development-only assemblies (editor, build tooling, ImGui, MSBuild, Roslyn) |
| BRLB508 | Every file matches its manifest size and SHA-256 (packages are checked by identity, BRLB514); no debug UI in a game without dev tools |
| BRLB509 | Warning for files that are not part of the build (`Logs/` is ignored) |
| BRLB519 | The executable carries a verification key, and `package.sig` is a valid signature of the manifest by it |
| BRLB514 | Every package listed opens with the executable's key (or the given keys), is signed by the executable's key, is exactly the package listed (GUID, header hash, build id), and no file is in two packages |
| BRLB515 | Every file of every package reads back: chunk hashes, authentication tags, decompression |
| BRLB518 | No shipped content contains a private key |
| BRLB510 | The runtime configuration loads, and its startup scene exists |
| BRLB511 | Every script asset has bytecode that passes the verifier |
| BRLB512 | The asset index loads, and every indexed asset is in the packages |
| BRLB513 | The C# scripts assembly named in the manifest is in the content |
| BRLB516 | Layout: globals first and only once, the index and runtime configuration in globals, each level holds one scene, each asset is in the package the index names |
| BRLB517 | No assembly or native library of a module the game does not have (with dev tools, what the debug UI references is allowed) |
| BRLB520 | `--run`: the game started, rendered N frames and exited with code 0 |

## Diagnostic codes

A code means one thing. Problems that somebody new to the engine meets come with a line "What to do" (`BuildAdvice`), in the Console and in Build Settings.

| Range | Stage |
|---|---|
| BRLB1xx | Project, profile, output folder and key (`100` load, `101` unknown profile, `102` configuration, `103` target, `104` output folder, `105` name clash, `106` engine not found, `107` key created, `108` invalid key file, `109` a project from before [project profiles](../engine/project-profiles.md) mixes 2D and 3D content, `110` warning: building a project from before profiles with its inferred profile, `111` unknown or unavailable scripting backend, `112` signing key unreadable, `113` signing key inside `Assets/`, `114` warning: Release build signed with the development key, `115` invalid DLC name or folder, `116` warning: DLC key file written, for the server only, `120` engine version could not be resolved, `122` invalid bundle root, kind or name, `123` an asset a bundle cannot hold (scripts, refused types), `124` warning: a bundle references an asset that is not in the project, `128` a module without an Android build, `129` ahead-of-time scripts in an Android build, `130` warning: Android builds are not run, `135` warning: browser builds are not run, `136` warning: a build for another system is not run, `121` warning: engine built without Git metadata) |
| BRLB2xx | Content (`209` created a missing `.meta`, `201` asset index, `202` unreadable, `203` import settings, `204`/`205` import errors and warnings, `206` missing referenced asset, `207`/`208` scene and prefab loading, `220`/`221` model import errors and warnings, `222` model without an artifact, `223` warning: an unreferenced scene, prefab or audio clip is not shipped, `224` warning: no streaming proxy for a texture) |
| BRLB3xx, CSxxxx | C# scripts (`301` scripts project missing; compiler errors keep their `CS` codes and source positions) |
| BRL1xxx–3xxx | `.brlss` errors from the compiler; see the [language reference](../scripting/language.md) |
| BRLB4xx | Packaging (`401` host project missing, `402` dotnet not found, `403` publish failed, `404` no Node.js for a browser build from the sources, `419` warning: native dependencies of game code not packaged, `405` crash handler not published, `409` previous build in use, `414` warning: the Visual C++ runtime is not shipped) |
| BRLB5xx | Validation (table above) |
| BRLB6xx | [Engine modules](../engine/modules.md#project-switches): `601`-`604`, `609` catalog errors, `605` module of the other profile, `606` unknown module, `607` required module disabled, `608` content of a module the project does not have, or a used module that is disabled or of the other profile, `610` info: enabled as a dependency |

## Reproducible builds

The build uses deterministic compilation (`Deterministic`, `ContinuousIntegrationBuild`), a fixed file order, a build id hashed from the inputs (package GUIDs, key salts and synthetic nonces derive from it; the engine counts with its source revision, not its build number) and a committed key. The manifest contains no machine paths. It does contain the engine build (build number, build id and time). Every build gets a new one, so pass a fixed engine version for a reproducible build: `BRLS_REPRODUCIBLE=true` with `BRLS_BUILD_NUMBER` and `BRLS_BUILD_TIMESTAMP` (or `SOURCE_DATE_EPOCH`), see [engine versioning](../architecture/versioning.md#reproducible-builds). With them, building the same sources twice gives an identical manifest, including the hash of every file and each package's header hash. The 64 ECDSA signature bytes of each package and of `package.sig` differ between builds (ECDSA signing is randomized); everything else in a package is identical. This holds for an incremental rebuild and for a rebuild after deleting `Library/Build`, and `PackagingTests.Rebuild_IsByteForByteIdentical` checks it.

## Engine location

Tooling finds the engine it builds with in one of two ways:

- `BRLS_ENGINE_ROOT`, if set.
- Otherwise, the first parent folder of the running tool that is the engine's source tree (`Borealise.Engine.sln`) or an
  installed engine (`Engine/version.json`).

From the source tree, the first build of each project and profile compiles the engine into
`Library/Build/<profile>/artifacts`. Later builds are incremental and take about 5–10 s.

### Installed engine

A release (`scripts/Package-Release.ps1`, run after `scripts\build.cmd Release`) holds no sources. On Linux the same script
(PowerShell 7, after `scripts/build.sh Release`) makes the linux-x64 one: a `.tar.gz` without the browser host and with the crash handler
for JIT games only, plus `install.sh`, which adds the editor to the desktop's menu and `brls` to `~/.local/bin`. A .NET SDK in `~/.dotnet` only (where
Microsoft's install script puts it) is named in both, since programs do not look for it there. https://borealise.app/install.sh
(and `install.ps1`) downloads the SDK and a release and runs this.

| Path | Contents |
|---|---|
| `Editor/` | The editor in its clean layout, with the browser host and the .NET runtime it was built with (`Dependencies/Runtime`), so it starts without .NET installed |
| `CLI/` | `brls` |
| `Engine/version.json` | The engine build's metadata; marks the folder as an installed engine |
| `Engine/Packages/` | The engine's libraries and `Borealise.Engine.Sdk` as NuGet packages, a local feed |
| `Engine/GameHost/` | The game host's startup project, with `Directory.Build.props`, `Directory.Packages.props` and `NuGet.config` beside it |
| `Engine/WebHost/` | The browser host's startup project, with the page and its script already bundled in `site/`: browser builds there need .NET's `wasm-tools` workload (BRLB416 says how to get it), but no Node.js |
| `Engine/CrashHandler/` | `BRLSCrashHandler`, published: `jit/` and `aot/` |
| `Engine/BrowserHost/` | `BRLSBrowserHost` with CEF, published with a private runtime |
| `templates/` | Project templates |

Exports still compile the game host per game (its name, keys and modules), but against the packages
(`BrlsEnginePackages=true` swaps its project references for package references). The crash handler and the browser
host are copied as they are. Game scripts of projects created from an installed engine reference `Borealise.Engine.Sdk`
from `Engine/Packages`; created from the source tree, they reference the engine projects. The .NET SDK is still
needed, and the first export restores the engine's third-party packages from nuget.org. `brls editor` starts
`Editor/Borealise.Engine.Editor.exe`.

## Limitations

- Only `win-x64`, `linux-x64`, `browser-wasm` ([web export](web-export.md)) and `android` ([Android export](android-export.md)) are supported. Other runtime identifiers are rejected (`BRLB103`).

## Linux

`--target linux-x64` (or `"target": "linux-x64"` in a profile) builds a Linux game from Windows or Linux. The layout is
the same as on Windows: the executable (the game's name, no extension) with its private .NET runtime in
`Dependencies/Runtime`, and the native libraries as `lib*.so` in `Dependencies/Native` (`libglfw.so.3`,
`libopenal.so`, `libvma.so`, `libcimgui.so` with dev tools), from the same NuGet packages.

What the player's system needs:

| Needed | For |
|---|---|
| glibc 2.34 or newer (Ubuntu 22.04, Debian 12, Fedora 35) | GLFW, OpenAL Soft and VMA. An older system gets exit code 4 and the reason in the log |
| X11 or Wayland, with libX11, libXcursor, libXi, libXinerama, libXrandr on X11 | The window. GLFW takes Wayland when the session has it. Every desktop has these |
| A driver with Vulkan 1.3, or OpenGL 3.3 (the 2D fallback) | Drawing. With neither, exit code 4 |
| OpenSSL (`libssl.so.3` or `1.1`) | Package signatures and HTTPS |
| `libatomic.so.1`, `libpulse.so.0`, `libasound.so.2`, optional | The Discord SDK, in games that use it. Fedora and Debian often have no libatomic: the game then runs without Discord |
| `libicu`, optional | Culture formats and sorting. Without it the game runs with invariant ones |

- A native library that does not load never stops the start: the log names it and what it was missing.
- Saves go where .NET puts local application data: `$XDG_DATA_HOME`, or `~/.local/share` (created when missing).
- The zip must keep the executable bit: pack it on Linux (the build server does), not on Windows.
- No crash handler: its report window is Win32. A crash is written to the console and to `game.log`.
- The browser module is Windows only (`BRLB126`).
- Ahead-of-time scripts (`"scriptingBackend": "aot"`) build only on Linux: NativeAOT compiles for the system it runs on (`BRLB127`).
- The test run (`--run`) is skipped when building for another system (`BRLB136`).
- If the game's C# scripts use NuGet packages with native libraries, those libraries are not packaged. The build warns with `BRLB419`.
- `.brlss` sources are stored (encrypted) next to their bytecode, so the asset index stays complete. The runtime never reads them.
- The Windows executable carries the project's window icon (`window.icon`, as an `.ico` at 16 to 256 pixels). A game
  without one, or whose icon cannot be read (warning BRLB410), gets the engine's icon, in the window too.
- The executable's version resource has the game's name and the engine's version. There is no installer, and no Authenticode signing of the executable (packages and the manifest are signed; see above).
