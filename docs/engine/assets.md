# Assets

`Borealise.Engine.Assets` indexes a project's `Assets/` folder. Every asset has a stable GUID that is independent of its path, so renaming or moving an asset never breaks references to it.

## Metadata

Each asset file has a sidecar `<file>.meta`. Commit meta files together with the assets:

```json
{
  "schemaVersion": 1,
  "guid": "0f5e0000-0000-4000-8000-000000000003",
  "settings": { "filter": "linear", "wrap": "clamp", "generateMipmaps": false, "pixelsPerUnit": 16.0 }
}
```

| Situation | Behavior |
|---|---|
| New file | The editor writes a meta with a new GUID and complete default settings. |
| Incomplete settings | The missing ones are added with their defaults. What is in the file is never taken out or changed by a refresh. |
| Settings or values this engine does not know | Ignored with a warning, and left in the file: a newer engine may have written them. Changing another setting in the editor keeps them too. |
| Higher `schemaVersion` than this engine's | Written by a newer engine: the asset is used, with a warning, and the file is never written. Changing its import settings needs the newer engine. |
| Unreadable meta, or no valid `guid` | Reported as an error and the asset is skipped. The meta is never overwritten, because its GUID may still be recoverable. |
| Copied file + meta (duplicate GUID) | The copy gets a new GUID, with a warning. If its meta is a newer engine's, the copy is skipped with an error. |
| `"alwaysInclude": true` | Builds ship the asset even when nothing references it, for content the game loads by a path computed at run time. Kept when the meta is rewritten; `AssetDatabase.SetAlwaysInclude` sets it. See [usage analysis](modules.md#usage-analysis). |
| Meta whose asset no longer exists | Reported as an orphan; not deleted automatically. |
| File renamed outside the editor together with its meta | Detected as a move; the GUID is kept. |
| Folders, `*.tmp`, dot-files | Not assets. |

A meta is written next to its file and swapped in, so a crash or a full disk leaves the old one whole.

## Version control

The engine ends lines the same way (LF) on every system in scenes, prefabs, metas and its other JSON files, so saving a scene on Windows and on Linux
gives the same bytes. New projects also get a `.gitattributes` that tells git so, and which files are binary. For an older project, copy it from
`templates/Empty2D/.gitattributes` and commit; a file saved on Windows by an older engine changes its line ends once, with its next save.

## Asset database

```csharp
var editing  = AssetDatabase.OpenForEditing(assetsDir, libraryDir); // editor: writes metas + Library/AssetDatabase.json
var readOnly = AssetDatabase.OpenReadOnly(assetsDir);               // standalone games: reads metas only, writes nothing
```

Pass `ModelImporters.WithDefaults()` (from `Borealise.Engine.Assets.Models`) to import 3D models; the editor, Player and build
do. `OpenReadOnly(assetsDir, artifactsLibrary: libraryDir)` reads imported model artifacts without importing anything.

- **Refresh** rescans the folder. A `.meta` is read again only when its size or modification time changed. A file is reimported only when its size or modification time changed *and* its SHA-256, normalized settings or importer version differs. A file that was touched but is identical only updates the cache.
- **Import cache:** `Library/AssetDatabase.json` stores each asset's type, status, messages, facts (e.g. texture width and height) and dependencies. It is written only when something in it changed, whole or not at all. It is derived data: if it is corrupt it is rebuilt.
- **Editing operations:** `Move`, `Delete`, `WriteText` and `WriteFiles` (atomic per file, one refresh for the batch), `UpdateSettings` (rewrites the meta, then reimports) and `Reimport`. `AssetsChanged` fires after any change; the texture cache and prefab provider use it to evict stale entries.
- **Dependencies:** importers collect every `"asset:<guid>"` string. `GetDependents` lists the assets that reference a given asset (the editor warns about them before a delete). `CollectDependencies` returns the transitive closure of a set of roots. `brls build` ships only what the game reaches ([usage analysis](modules.md#usage-analysis)) and fails on references to assets that do not exist.
- **Artifacts:** an importer can produce derived files (`AssetImportContext.Artifacts`). They are written to `Library/Artifacts/<guid>/<name>` only when the import succeeds, so a failed reimport keeps the last good one; they are deleted with the asset. `ReadArtifact(guid, name)` reads them through the virtual file system, from the packages in exported games. Importers that opt in (`ReimportWhenDependenciesChange`) reimport when one of their **import inputs** (`AssetImportContext.ImportInputs`, files whose content the import read, such as a glTF's `.bin`) is added or reimported. When files are added, they also reimport if their last import reported problems. Plain dependencies (a model's textures and remapped materials) do not trigger a reimport.
- **Background imports:** `Refresh(background: true)` runs importers that opt in (`ImportsInBackground`, the model importer) on a worker thread, one import at a time. The editor refreshes this way, so dropping a large FBX in does not freeze it.
  - The asset shows `AssetImportStatus.Importing` and keeps its last good artifacts, so scenes keep drawing the old model.
  - `CompleteBackgroundImports()`, called on the database's thread (the editor calls it every frame), writes the new artifacts, updates the record and raises `AssetsChanged`. `WaitForBackgroundImports(timeout)` waits for them (tools and tests).
  - The worker resolves other assets from a snapshot taken by the refresh and never touches the live database. An importer exception fails the asset with its message.
  - A later import of the same asset wins: a synchronous one (`UpdateSettings`, `Reimport`, a plain `Refresh`) or a newer background one drops the older result. A file still importing from the same content and settings is not queued again.
  - A cache saved meanwhile records the asset as stale, so it imports again on the next open.
  - The initial open, the Player and the build import synchronously.
- **Diagnostics:** missing, orphaned or corrupt metas, duplicate GUIDs, failed imports, and references to missing assets.
- **Asset paths** are a trust boundary: `AssetPaths.Resolve` rejects absolute paths and anything that leaves `Assets/`.

## Importers

| Importer | Extensions | Type | Validates and extracts |
|---|---|---|---|
| Texture | .png .jpg .jpeg .bmp .tga .svg | Texture | Decodes the image; width and height. Settings: filter, wrap, mipmaps, pixels per unit, `svgScale` (SVG only). See [SVG textures](#svg-textures). |
| Scene / Prefab | .brls / .brlsprefab | Scene / Prefab | Readable JSON with `gameObjects`; a prefab needs exactly one root; dependencies |
| Json | .json | Json | Valid JSON; dependencies |
| AnimatorController | .brlsanimator | AnimatorController | The state machine is valid (states, parameters, conditions, transitions); counts. See [models](models.md#animator-controllers). |
| Shader / Text | .glsl .vert .frag / .txt .md .csv | Shader / Text | Valid UTF-8; line count |
| Script | .brlss | Script | Compiles; the errors of the [language](../scripting/language.md#diagnostics) with file, line and column |
| Material | .brlsmat | Material | Valid [material](../graphics/materials-and-lighting.md); shaders and textures are dependencies |
| Animation | .brlsanim | Animation | A valid [sprite animation](animation.md) |
| TileSet | .brlstiles | TileSet | A valid [tile set](tilemaps.md#tile-sets-brlstiles); its sheet is a dependency |
| CameraPicture | .brlsview | CameraPicture | The size of a [picture a camera draws into](game-2d.md#several-cameras-split-screen-and-a-map), 1 to 4096 |
| UILayout | .brlsui | UILayout | A valid [UI layout](../ui/ui-system.md); fonts and images are dependencies |
| ParticleSystem | .brlsparticle | ParticleSystem | Valid [particle settings](particles.md#brlsparticle-assets) |
| Terrain | .brlsterrain | Terrain | A valid [terrain world](terrain.md) |
| Web | .html .htm .css .js .mjs | Web | Valid UTF-8; line count. Files under `Assets/Web` are served to [embedded browsers](browser.md) at `brls://game/` and always ship. |
| Audio | .wav .ogg .mp3 | Audio | The signature of the format. Setting: `loadType` ([streaming](audio.md#resource-lifetime)) |
| Font | .ttf .otf | Font | TrueType/OpenType signature |
| CilAssembly | .cilasm | CilAssembly | A PE image: a [sandboxed C#](../scripting/sandboxed-csharp.md) assembly. Code, so bundles carry it only when the game's policy names the type and the game checks the assembly. |
| Model | .fbx .gltf .glb | Model | Assimp (FBX) or SharpGLTF (glTF); writes the `model` artifact. See [models](models.md). Without the model importer (runtime), model files only get the Model type. |

Any other extension still gets a GUID, with type `Unknown`.

### SVG textures

`.svg` files are textures rasterized when they load (`SvgRasterizer` in `Borealise.Engine.Graphics`, pure C#). The pixel size is
the document's `width`/`height` (else its `viewBox`) times `svgScale` (default 1, at most 64; the editor's inspector
shows it as **SVG scale**). The largest side is 8192 pixels.

- **Drawn:** `path` (every command), `rect` (rounded too), `circle`, `ellipse`, `line`, `polyline`, `polygon`, `g` and
  nested `svg`; fill and stroke colors and widths, `fill-rule`, opacity (group, fill, stroke), `transform`, `viewBox`;
  attributes or `style="..."`. Anti-aliased. Strokes have round joins and caps.
- **Not drawn, reported as import warnings:** text, images, `use`, filters, masks, clip paths, dashes, markers and
  `<style>` sheets. Gradients and patterns use their first stop's color.
- DTDs are refused: SVG files are untrusted input.

## References from gameplay data

```csharp
[AssetType(AssetTypes.Prefab)]
public AssetRef OrbPrefab;   // persisted as "asset:<guid>", or null when empty
```

A reference can name a part of an asset, a **sub-asset**: `"asset:<guid>#mesh/Body"` is the mesh `Body` of a model
(`AssetRef.SubAsset`), `"asset:<guid>#sprite/7f3a"` a [picture cut out of a texture](#pictures-cut-out-of-a-texture). Dependencies and the scene preloader read the GUID part.

- **Built-in uses:** `SpriteRenderer.Texture` is an `AssetRef`.
- **Gameplay API:** `Prefab.Instantiate(prefab, position)` and `SceneManager.LoadScene(AssetRef)`.
- **At runtime:** `ResourceCache.GetTexture(AssetRef)` loads the texture with the sampler from its import settings, always the whole one. `ResourceCache.GetSprite(AssetRef)` gives what the reference shows: the texture and the part of it, the pivot and the border.

## Pictures cut out of a texture

One picture can hold many sprites. The [Sprite Cutter](../editor/editor.md#sprite-cutter) cuts it, and the cuts are kept in the texture's import settings, in its `.meta`:

```json
"sprites": [ { "id": "7f3a", "name": "walk_0", "rect": [0, 0, 16, 24], "pivot": [0.5, 0], "border": [0, 0, 0, 0] } ]
```

- `rect` is x, y, width and height in pixels from the top-left; `pivot` counts from the bottom-left, 0 to 1; `border` is the frame that keeps its size when the picture is stretched: left, top, right, bottom.
- References name the `id`, so a cut can be renamed, moved and resized without breaking anything. A reference to a cut that is gone shows the sign of a missing picture and is logged.
- **What shows cuts:** `SpriteRenderer.Texture`, 2D particles, and in the UI images, backgrounds and dropdowns. `SourceRect` counts from the corner of the cut. `SpriteRenderer.ShowWholeOf(picture)` changes the picture together with its size and pivot.
- **What takes whole textures only:** normal maps, tile sets, models and materials. `[AssetType(AssetTypes.Texture, WholeOnly = true)]` says so for a field of yours.

## Prefabs

- **Format:** a `.brlsprefab` is a scene document holding a single root object and its children.
- **Instantiating:** every object and component gets a fresh id. References inside the prefab (for example a turret's reference to its own barrel) are rewritten to point at the new copy, so any number of instances can coexist.
- **In a running scene:** all data is loaded before `Awake` and `OnEnable` run.
- **Links:** a copy put in a scene by the editor remembers its prefab (`GameObject.Prefab`, `"prefab"` in the file, on the copy's root). Copies made by a running game do not; there the link means nothing. Each object and component of a copy also remembers which one of the prefab's it is (`"source": { "<prefab guid>": "<id in its file>" }`), so it stays the same one when it is renamed, reordered or moved. Builds leave these keys out. A scene saved by an older engine gets them when the editor opens it, by name, and keeps them once saved; an older engine that opens a newer scene warns about the key and drops it when it saves.
- **Apply to all** (Properties, `PrefabLinks.Apply`) saves a copy to the prefab and updates all others: in the open scene as one undo step, and in the project's other scenes and prefabs directly in their files, which undo brings back too unless something else changed them since. What was changed on a copy stays: a value follows the prefab only where the copy still had the prefab's old value. The root's name and place are each copy's own.
- **One change at a time:** a field whose value is not the prefab's has a blue line and a bold name; right-click the name for **Revert to prefab** and **Apply to prefab**. The "3 changes" button lists all of them, with added, removed and moved objects and components (`PrefabLinks.Changes`, `Revert` and `Apply` with a `PrefabChange`). With several objects selected, Revert goes to each. A list or a structure is one value.
- **A prefab by itself:** double-click it in Project, press the arrow at a copy in Structure, or **Open** in Properties. The Scene view shows only the prefab, on a blue ground, with the way back over it (`Main > Enemy`). **Ctrl+S** saves it and updates every copy at once. **Back** returns to the scene, where all of it is one undo step, files included. A prefab inside it opens the same way, one level deeper. What you create or drop there goes into the prefab. Play saves it, plays the scene you came from and brings the prefab back at Stop.
- **Variants:** a variant is a prefab that follows another one wherever nothing else was chosen in it: a fast enemy is the enemy with another speed. **Create Variant** in a prefab's menu in Project, or **Make a variant of the prefab** in the menu of a changed copy. Changes go from the prefab to its variants, their variants and the copies of all of them. Its own changes show when it is open, as on any copy; **Unlink** its root and it is a prefab of its own. If the first prefab is deleted, the variant keeps working: it is saved whole.
- **In itself:** a prefab that contains a copy or a variant of itself, also through others, is refused when it is saved.
- **Revert** makes a copy like its prefab again, **Unlink** makes it an ordinary object.
- **What points outside:** a prefab cannot point at an object of one scene. When a copy is applied (or a prefab made) with such a field, say Target set to the scene's player, the field is empty in the prefab, the Console names it, and the copy keeps its own.
- **Limitation:** in scenes that are not open and were last saved by an older engine, objects are matched by name under their parent, as that engine did.
