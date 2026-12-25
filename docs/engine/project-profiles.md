# Project profiles

Every project is **2D**, **3D** or an **app**. The profile is the project's primary rendering mode. It decides which engine modules the project gets, which editor tools open, and which runtime modules an export ships. An [app](apps.md) has an interface and no world, and draws only when something changes. The profiles are mutually exclusive. There is no hybrid profile, and a project never becomes one through its content.

> Status: the profile is stored, validated, migrated and chosen at creation (phase 1), and the editor's Scene view follows it. It selects the project's [engine modules](modules.md), which the game host starts and validation enforces (phase 2). Build-time stripping of the other profile's assemblies follows in phase 3; until then, exports still contain every engine module.

## In the project file

```json
{
  "schemaVersion": 2,
  "name": "MyGame",
  "profile": "3d",
  "startupScene": "Scenes/Main.brls"
}
```

- `profile` is `"2d"`, `"3d"` or `"app"`, in any case, and is required from schema version 2. Any other value, a number, or a missing profile in a version 2 file fails to load with a `SerializationException` that names `profile`.
- In code it is `GameProject.Profile` (`Borealise.Engine.Modules.ProjectProfile.TwoD` / `ThreeD` / `App`). `Borealise.Engine.Modules` has no engine dependencies, so tooling, runtime and editor all read the same definition.

## Creating a project

```bat
scripts\brls.cmd new MyGame --profile 2d            :: Empty 2D Project (empty-2d)
scripts\brls.cmd new MyGame --profile 3d            :: Empty 3D Project (empty-3d)
scripts\brls.cmd new MyApp --profile app            :: Empty App (empty-app)
scripts\brls.cmd new MyGame --template basic-2d     :: the template's profile
```

`brls new` needs a profile: `--profile`, or a `--template` (each template declares one). A template of the other profile is refused (`--profile 3d --template basic-2d`). `brls new --list` shows each template's profile.

In the editor's **Project Hub**, New Project asks for 2D, 3D or App first, then offers that profile's templates, starting with its empty one.

| Template | Profile | Contents |
|---|---|---|
| `empty-2d` | 2D | A camera in an empty scene. |
| `basic-2d` | 2D | A player moved by a C# component, a goal, and a `.brlss` mission. |
| `empty-3d` | 3D | A perspective camera, a directional light and ambient light. |
| `platformer-2d`, `arena-2d`, `rpg-2d`, `together-2d` | 2D | Finished games ([getting started](../getting-started.md#a-finished-game-in-the-first-minute)). |
| `blocks-2d` | 2D | A finished game made of [blocks](blocks.md), without code. |
| `marble-3d`, `island-3d` | 3D | Finished games. |
| `empty-app` | App | A window with a text and a button. |
| `tasks-app` | App | A finished to-do app ([apps](apps.md)). |

A template is a folder in `templates/` with a `template.json`: `id`, `name`, `description` and `profile`. Its `.brlsproj` must declare the same profile; `ProjectTemplates.Create` checks this.

## Projects from before profiles

Schema version 1 files have no profile. They still load, with `GameProject.NeedsProfileMigration` set, and `ProjectProfileMigration` gives them one:

- **Inference.** The components in every scene (`.brls`) and prefab (`.brlsprefab`) under `Assets` are compared against the built-in components of each profile. Only 2D components (sprites, tilemaps, 2D lights, 2D physics) mean 2D. Only 3D components (meshes, 3D lights, environment, model animation, terrain, 3D physics) mean 3D. Shared components (camera, transform, audio, UI, missions) and game components count for neither. A project with no profile-specific content is 2D, the engine's only mode before profiles; the message says so.
- **Conflicts.** 2D and 3D content together is a conflict. Nothing is chosen automatically: the user must choose.
- **Saving.** `Migrate` writes `"profile"` and `"schemaVersion": 2` and leaves every other setting as it was. The old file is first copied to `<name>.brlsproj.v1.bak`; an existing backup is never overwritten. The new file is written next to the old one and then swapped in, so a failed write leaves the original intact.

Where it happens:

| Tool | Unambiguous project | Mixed 2D and 3D content |
|---|---|---|
| Editor (open from the hub or the command line) | Saves the inferred profile with a backup, and logs why | The Project Hub explains the conflict, lists examples, and asks **Make it 2D** / **Make it 3D** |
| `brls migrate <project> [--profile 2d\|3d]` | Saves the inferred profile (or the given one) | Fails without `--profile`; with it, saves that profile |
| `brls build`, `brls validate` | Builds as the inferred profile with warning `BRLB110`; the project file is not changed | Error `BRLB109` |
| `brls run`, Player | Runs as the inferred profile and logs a warning | Does not start (exit code 2) |

A chosen profile must agree with the content: `--profile 3d` for a project with only 2D content is refused. Only a project with no profile-specific content, or a conflict, accepts either profile. Components of the other profile left in a conflicting project's scenes are reported by validation (`BRLB608`, see [modules](modules.md)).

Exported games always carry their profile. The packaged project file is written at the current schema version with the resolved profile, inferred if necessary.

## Editor

The Scene view follows the profile: 3D projects edit in the 3D view (orbit camera, transform gizmos, terrain tools), and 2D projects in the 2D view. The old 2D/3D toggle and the guess from scene contents are gone.
