# Editor extensions

A project can extend the editor with its own C# code: dockable windows, items in the **Tools** menu, and sections in
the inspector for its components. An SDK built on the engine uses this for its control panel (sign in, check, build
and upload content) instead of a separate program.

## The editor project

`scripts.editorProject` in the `.brlsproj` names a C# class library next to the game scripts:

```json
"scripts": {
  "project": "Scripts/MyGame.Scripts.csproj",
  "editorProject": "Editor/MyGame.Editor.csproj"
}
```

It references the scripts project and `Borealise.Engine.Editor.Extensions` (engine assemblies with `Private="false"`, as
the scripts do). It may reference anything else it needs (HTTP contracts, say); those are copied next to it.

- **Building.** The editor builds the editor project (`ScriptProject.ForEditor`), which builds the scripts with it,
  into `Library/EditorAssemblies`, and watches both folders: editing either reloads both.
- **Loading.** The game code loads as usual; the editor assembly loads into the same collectible generation, so it
  sees the game's types (`ComponentInspector<Health>`) and unloads with them. Its components are not registered.
- **Never shipped.** Exports, `brls run` and the Player build `scripts.project` only (`ScriptProject.For`), so the
  editor code and what it references never reach a game.
- A project without `editorProject` works as before. Importing an [editor package](packages.md) with editor code
  creates one.

## API (`Borealise.Engine.Editor.Extensions`)

No ImGui types: extensions draw through `IEditorGui`, which the editor implements (text is never a format string, so
a `%` is shown). The API depends on the engine only (enforced by `Architecture.Tests`).

| Type | What it is |
|---|---|
| `EditorWindow` | A dockable window. `Title`, `OnGui(IEditorGui)` every frame while open, `OnOpen`, `OnClose`. `Editor` gives the services. |
| `[EditorMenu("Group/Name")]` | On a window: an item in **Tools** that opens it; slashes make submenus. |
| `ComponentInspector<T>` | A section below the fields in Properties for components of `T`: `OnInspectorGui(gui, component)`. |
| `SceneGizmos` | Draws over the 2D Scene view in world units while its gizmos are on (the eye in the toolbar): `OnDrawGizmos(draw)` with `Line`, `Rectangle`, `FillRectangle`. For what the game's data means but nothing renders: collision cells, trigger areas, spawn points. |
| `IEditorGui` | `Heading`, `Text`, `Muted`, `ErrorText`, `SuccessText`, `Paragraph`, `Button`, `TextField` (with `password`), `Checkbox`, `Selectable`, `Section`, `SameLine`, `Separator`, `Space`, `Progress`. |
| `IEditorServices` | `ProjectDirectory`, `Scene`, `Selected`, `Edit(name, change)`, `Settings`, `Secrets`, `Assets(type)`, `ReadPrefab(guid)`, `OpenPrefab(path)`, `SavePrefab(guid)`, `OpenWindow<T>()`, `BuildBundleAsync(request)`, `Log(level, message)`. |

- **`Edit("Heal", () => health.Points = 100)`** is how an extension changes the scene: one step of Ctrl+Z, and the scene
  counts as unsaved. A change made without it cannot be undone, and nobody asks to save it when the editor closes. An
  `Edit` inside another is part of the same step. When the change throws, the scene goes back to what it was, the
  Console says why and `Edit` returns false. In Play Mode it changes the running game, as Properties does: Stop ends
  it, unless it is marked to be kept, and a change that throws there is not taken back.
- **Settings** (`IExtensionSettings`): small strings in `ProjectSettings/Extensions/<assembly>.json`, written at every
  change and meant to be committed (an SDK keeps which uploaded item a prefab is).
- **Secrets** (`IEditorSecrets`): per user and project, never in the project. On Windows under `%LOCALAPPDATA%/Borealise.Engine/Secrets`,
  encrypted with DPAPI for the account. On Linux under `~/.local/share/Borealise.Engine/Secrets`, not encrypted, but only that user may
  read the file. Where neither works `Available` is false and nothing is stored.
- **`OpenPrefab("Worlds/Mine.brlsprefab")`** opens a prefab as a double click does, also one the extension wrote just now.
- **`SavePrefab`** before `BuildBundleAsync`: a build reads files, not what is open and unsaved.
- **`ReadPrefab`** instantiates a prefab asset into a throwaway scene to read it (which components its root has).
- **`BuildBundleAsync`** packages a prefab as a content bundle ([content bundles](../architecture/content-bundles.md))
  in the background, into `Builds/bundles`; the task completes off the editor's thread, so poll it from `OnGui`.
  Background work in general: start a task, keep it in a field, check `IsCompleted` in `OnGui`.

## Lifetime

- One instance of each window and inspector per loaded generation. A reload calls `OnClose` on open windows and
  creates new instances: keep what must survive in `Settings` (or `Secrets`), not in fields or statics.
- Which windows are open is kept in `Library/EditorExtensions.open`, so they come back after a reload or a restart;
  where they dock is in the editor's layout.
- An extension that throws (constructor, `OnGui`, `OnInspectorGui`) is logged to the Console and skipped until its
  code reloads; it cannot take the editor down.
- As with game code, nothing static may keep the extension's types alive, or the old generation is not unloaded
  (the Console warns).

## Example

```csharp
using Borealise.Engine.Editor.Extensions;

[EditorMenu("My Game/Health Tool")]
public sealed class HealthTool : EditorWindow
{
    public override string Title => "Health Tool";

    public override void OnGui(IEditorGui gui)
    {
        gui.Heading("Players");
        if (Editor.Selected?.GetComponent<Health>() is { } health && gui.Button("Heal"))
        {
            Editor.Edit("Heal", () => health.Points = 100);
        }
    }
}
```
