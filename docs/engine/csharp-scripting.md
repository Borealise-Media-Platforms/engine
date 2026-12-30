# C# game scripting

Game components are written in C# in a class library that belongs to the project. This is separate from the `.brlss` gameplay scripting language and its [virtual machine](../scripting/language.md).

## Project setup

```json
// MyGame.brlsproj
"scripts": { "project": "Scripts/MyGame.Scripts.csproj" }
```

```xml
<!-- Scripts/MyGame.Scripts.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <Import Project="../Library/Engine.props" Condition="Exists('../Library/Engine.props')" />
  <Import Project="$(BrlsEngineRoot)/src/Sdk/GameplayReferences.props" />
  <ItemGroup>
    <ProjectReference Update="@(ProjectReference)" Private="false" />
  </ItemGroup>
</Project>
```

- **What game code references:** only the gameplay API: from the engine's source tree, the projects
  `src/Sdk/GameplayReferences.props` lists; with an installed engine, the `Borealise.Engine.Sdk` package, which bundles the
  same ones. The editor, ImGui and graphics backends are not available to game code.
- **Where the engine is:** `Library/Engine.props` says it (`BrlsEngineRoot`, `BrlsEngineVersion`). The editor and `brls` write it whenever
  they open or build the project, so the project itself is the same for everybody and an engine update needs no change in it. After cloning a
  project, open it in the editor (or run `brls validate .`) once before opening it in an IDE. A project made by an older engine has the path of one computer in its
  `.csproj`; it is changed at the first open, and the old file is kept in `Library/Recovery/Before`.
- **NuGet packages:** add them with `<PackageReference>`; their libraries go beside the scripts and into the exported game.
- **Path rules:** the scripts project path must stay inside the project folder.
- **Build output:** `Library/ScriptAssemblies/` (gitignored). A source stamp there records which sources were built.
- Every public, non-abstract `Component` subclass with a public parameterless constructor is registered automatically. No attribute is needed: a component is saved under its full type name (`Namespace.Class`). After renaming or moving a class, add `[ComponentAlias("Old.Namespace.OldName")]` and scenes saved under the old name still load, and they are saved under the new name from then on. `[ComponentId("...")]` fixes the id explicitly; you rarely need it.

> **Security:** compiling runs `dotnet build`, which executes the project's MSBuild logic. Opening an untrusted project runs its code, as it would in Visual Studio or Unity.

## Fields in Properties

Public fields, and private ones with `[SerializeField]`, show in the editor's Properties. These attributes, all in `Borealise.Engine`, say how:

```csharp
public sealed class Jumper : Component
{
    [Header("Jumping"), Tooltip("How high it goes, in units.")]
    [Range(0, 10)] public float Height = 3f;

    [Space, Multiline(4)] public string Story = "";
}
```

| Attribute | In Properties |
|---|---|
| `[Range(min, max)]` | A slider beside the number, which the editor keeps between the two. On a list, for each number in it. |
| `[ShowWhen(nameof(Explodes), true)]` | Shown only while another field has this value, or one of several |
| `[Header("...")]` | A heading over the field |
| `[Tooltip("...")]` | What shows when the mouse rests on the name. Without it that is the field's `/// <summary>`. |
| `[HelpUrl("https://...")]` | On the class: a button in the component's help that opens this page. |
| `[Multiline(lines)]` | A box for a text of several lines, 3 at first |
| `[Space(height)]` | An empty space over the field, 10 pixels at first |

They are for the editor only. Nothing of them is saved in a scene, and a game does not read them: its code may set a number outside its range.
A script that also uses `System.ComponentModel.DataAnnotations` has to write `[Borealise.Engine.Range(0, 10)]`.

A component that does not work without another one says so: `[RequireComponent(typeof(Rigidbody2D))]` over the class. Adding it, in the editor or with
`AddComponent`, adds the other one too.

## Waiting

```csharp
public override async void Start()
{
    await Wait.Seconds(this, 2f);              // of the game: stands still in a pause
    await Wait.RealSeconds(this, 2f);          // also in a pause
    await Wait.Until(this, () => _open);       // asked once a frame
    await Wait.NextFrame(this);
    await Wait.FixedUpdate(this);              // before the next step of the physics
    GameObject.Destroy(5f);                    // in five seconds of the game
}
```

- The first word says whose waiting it is. When that component or its object goes, the method ends where it waits. Its `finally` and `using`
  blocks run, and the console says nothing.
- `Wait.Stop(this)` ends everything the component waits for.
- While the component or its object is switched off, the waiting stands still.
- A new scene ends the waiting, except on objects with `DontDestroyOnLoad`: they take it along.
- .NET's own delay knows neither the pause nor that the object is gone. The script editor marks it.
- `Time.TimeSinceStart` counts from the start of the game, `Time.TimeSinceSceneStart` from the start of the scene.

## Loading

`GameAssemblyHost` loads each generation of game code into its own collectible `GameAssemblyLoadContext`:

- **From bytes:** assemblies (and their `.pdb`, for line numbers in stack traces) are loaded from bytes, so build output is never locked.
- **Host assemblies always win:** any assembly the host already has (engine, framework, Newtonsoft.Json, anything next to the host) resolves to the host's copy. Game code therefore shares the engine's `Component` type and cannot replace engine assemblies.
- **Alive until unloaded:** a context stays referenced until `GameAssemblyHost.Unload`, even when the host keeps only
  the code's objects; otherwise the GC could take it, and the code's first use of another assembly would fail.
- **Load problems become diagnostics** instead of crashes:

| Code | Problem |
|---|---|
| `LOAD001` | Unreadable or invalid assembly |
| `LOAD002` | Type load failures |
| `LOAD003` | Component without a public parameterless constructor (warning) |
| `LOAD004` | Component id clash |

## Hot reload in the editor

`ScriptReloadController` compiles in the background: at once after a save in the Script Editor, within a second after one in another program.

- A save during a build stops that build and starts one with the new text (not when the engine is built from its sources along with the scripts).
- NuGet is asked about packages only when something that names them has changed: a project, `.props` or `.targets` file, `nuget.config` or `global.json`.
  When a build without asking fails for another reason than the C# code, it is done again with asking.
- Whether the old code has left the memory is looked at a little at a time, and not while the game plays.

When a build succeeds:

1. The edit scene is saved to JSON while the old types are still registered.
2. The new generation is loaded and its components replace the old ones in the `ComponentRegistry`.
3. The scene is loaded back from the JSON. Data, ids, references, the selection and the unsaved-changes flag all survive. Components whose class was removed become `MissingComponent`, and their data is kept.
4. The old generation is unloaded. A couple of seconds later the controller starts to check that it was actually garbage-collected, and logs a warning if something still holds it.

Rules:

- **Static fields** in game code reset on reload.
- **Compile errors** are shown in the Console with file, line and code. The last good code stays loaded, and Play Mode is blocked until the errors are fixed.
- **During Play Mode** the new code is applied live:
  - The running game is saved with the old types, together with the progress of every `MissionRunner`. It is then loaded back with the new types and continues.
  - Kept: serialized fields (public fields and `[SerializeField]`), transforms, objects spawned at runtime, the game clock, and mission progress.
  - Reset: private fields and statics. Components run `Awake`/`Start` again, and sounds restart.
  - The edit scene is reloaded too, but Play Mode changes still never reach it.
  - **Edit > Preferences > Scripts** can make the game start over instead, or keep the old code until Stop. **Start Over** in the toolbar and the Edit menu begins the game again at any time.
- **On editor startup**, the scene is opened after the first script load, so its components resolve directly.

### Why unloading needs care

A collectible load context is only freed when nothing references its types. The engine releases its own references on unload: registry entries, `ComponentTypeInfo` cache entries, and `TypeDescriptor` metadata.

Newtonsoft.Json is the hard case. It keeps process-wide reflection caches (`ThreadSafeStore`) keyed by `Type` and `MemberInfo`, and has no API to clear them. Investigation showed these caches alone kept every serialized generation alive. `ReflectionCacheCleaner` clears them by reflection on unload; they repopulate on demand. A test fails if a Newtonsoft upgrade moves those internals, and the reload tests verify actual collection with a `WeakReference`.

Editor code that inspects game types must drop its per-type caches on `Reloaded`; the editor's Properties do this. Tests must not keep old-generation objects in locals of an `async` method, because those live in the state machine.

## Debugging

**Tools > Debug C#** shows the editor's process number and sets up VS Code (it adds an entry to the project's `.vscode/launch.json`, beside what is there).

1. Attach the debugger to the editor: **Debug > Attach to Process** in Visual Studio, **Run > Attach to Process** in Rider, F5 in VS Code with the C# extension.
2. Set breakpoints in the scripts and press Play.

A breakpoint stops the whole editor, because the game runs inside it. To keep the editor going, start the game apart: `brls run <project> --wait-for-debugger`
names its process and waits until a debugger is there, so breakpoints in `Awake` and `Start` are hit too.

Mission scripts (`.brlss`) have a debugger of their own in the editor; see the [language reference](../scripting/language.md#debugging).

## Running outside the editor

```bash
dotnet run --project src/Tooling/Borealise.Engine.Player -- samples/SceneDemo
```

- **Player:** `Borealise.Engine.Player` is the development runner. It compiles the scripts if they are out of date, loads them, and runs the project.
- **Exit codes:** 3 if game code fails to compile or load.
- **Exported games:** `brls build` compiles the scripts with the profile's configuration and stores them in the globals content package under `Scripts/` (without assemblies the host ships). The game host loads them from memory into the same collectible context, without the SDK. See [building](../build-system/building.md).

## Tests

- `Borealise.Engine.Build.Tests` compiles real game code against the engine assemblies. It covers loading, reload with data preserved, unloading, compile error locations, load failures, and host-shared assembly resolution.
- `Borealise.Engine.Editor.Tests` covers hot reload end to end: initial compile, edit, compile error, fix, and live reload during Play Mode with game state kept.
