# Editor packages

An editor package adds a kit to a project, as a Unity package does: an SDK's components and its control panel, a tool
set, shared art. It is a `.brlsbundle` of kind `brls.package`. Unlike a [content bundle](../architecture/content-bundles.md)
it carries C# code, which compiles into the project and runs in the editor, so a person imports it because they trust
its author; games never load one (`ContentBundleFile.Open` refuses it).

Code: `Borealise.Engine.Build.EditorPackageFile` (format and checks), `EditorPackageImporter` (plan and import),
`brls package editor` / `brls package import`, the editor's **File > Import Package...** (`PackageImportDialog`).
Tests: `Build.Tests` (`EditorPackageTests`).

## What a package holds

A `.brlspack` package with `bundle.json` and files in three areas, each in a folder named after the package:

| Entry | Imported to |
|---|---|
| `bundle.json` | `{ "schemaVersion": 1, "kind": "brls.package", "name": "MyKit", "version": "1.2", "description": "..." }` |
| `Assets/MyKit/...` | `Assets/MyKit/...`, with the `.meta` files, so GUIDs (and references to them) survive |
| `Scripts/MyKit/...` | next to the game's C# project (`scripts.project`): `.cs` sources compiled with the game code |
| `Editor/MyKit/...` | next to the editor project (`scripts.editorProject`, [editor extensions](extensions.md)): `.cs` sources for windows and inspectors |

- **Own folders only.** Every file is under `<Area>/<Name>/`, so a package never writes into the project's own files
  and can be upgraded or removed as a whole.
- **Sources, not projects.** `Scripts/` and `Editor/` hold `.cs` files (and `.md` notes); `.csproj`, `.props`,
  `.targets`, solutions and project files are refused, so a package cannot change how the project builds. What its
  code references must be available to the project's C# projects (the engine modules a project compiles against).
- Names: letters, digits, `.`, `_`, `-` (up to 64, starting with a letter). At most 20 000 files and 512 MB.

## Importing

**File > Import Package...** in the editor (packages in Downloads and on the Desktop are listed; or type a path), or
`brls package import <project> --file MyKit.brlsbundle`. The editor shows the plan first:

- what is added, which files replace files of the project's (amber), which files of an earlier version are removed;
- which files stay because you changed them since the last import, with a box to have the package's instead;
- that it contains code, which runs in this editor;
- problems that block the import: an asset GUID that belongs to another asset of the project (the database would
  reassign it and break references), a damaged receipt.

Importing writes the files and records them in `ProjectSettings/Packages/<Name>.json` (the version, every file and its
sum). It happens as a whole: the new files are written to `Library/Recovery/Packages` first and then swapped in. When
one cannot be written, the project is as it was; when the computer goes off in between, the next start of the editor
takes the import back and says so. Files that were replaced or removed stay in that folder.
C# projects the package's code needs and the project lacks are created and set in the project file:
`Scripts/<Game>.Scripts.csproj` (`scripts.project`, as the Basic templates', so an Empty project works too) and
`Editor/<Game>.Editor.csproj` (`scripts.editorProject`; it references the scripts project and
`Borealise.Engine.Editor.Extensions`). The editor
refreshes the assets and recompiles; the package's windows appear in **Tools**.

**Upgrading** is importing a newer version. The project's own files are never touched, and what you changed in the
package's files is not lost:

| The file in the project | The new version | What happens |
|---|---|---|
| as the package brought it | has another one | replaced |
| as the package brought it | no longer has it | removed |
| changed by you | has the same as before | yours stays |
| changed by you | has another one | you are asked; yours stays unless you take the new one |
| changed by you | no longer has it | yours stays; you can let it go |
| deleted by you | has it | you are asked; it stays deleted unless you take it |

Line ends are not a change, nor are the default settings the editor writes into a `.meta`. `brls package import` never
asks: it keeps yours, says so, and takes the package's with `--take-new all` or `--take-new <file>,<file>`. A package
last imported by an engine that noted no sums asks about every file that differs. When all files of a package are
deleted, importing it starts afresh. Commit the receipt with the files.

## Making a package

Lay the files out in a folder as they are imported, then:

```bash
brls package editor <folder> --name MyKit --version 1.2 [--description "..."] [--output MyKit.brlsbundle]
```

`<folder>` holds `Assets/MyKit/`, `Scripts/MyKit/` and `Editor/MyKit/` (any may be missing); `bin/` and `obj/` are
skipped. The written file is checked as an import checks it. An SDK usually has a small script that copies its
sources into such a folder and runs this.
