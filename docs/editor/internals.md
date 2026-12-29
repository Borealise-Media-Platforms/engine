# How the editor is built

For people who change the editor. How to use it is in [the editor](editor.md).

## Projects

| Project | Role |
|---|---|
| `Borealise.Engine.Editor.Services` | UI-free editor logic: `EditorSession` (scene file, dirty state, atomic save), `Selection`, `PlayModeController`, `MemberInspector`, `SceneEditing` (picking, delete), `TransformGizmo` (hit testing, drag math, drawing). It is unit-tested and must not reference ImGui; an architecture test enforces this. |
| `Borealise.Engine.Editor` | Executable: ImGui backend, docked workspace, panels, dialogs. |
| `Borealise.Engine.Editor.Extensions` | The API projects extend the editor with: windows, Tools menu items, inspector sections ([editor extensions](extensions.md)). Engine-only dependencies, no ImGui. |

This replaces the nine Editor projects in the original proposal. They would have shared one ImGui context and the same services, so the only boundary that adds value is UI versus logic. Panels are folders in the exe.

## The shell

The editor's window is an [Avalonia](https://avaloniaui.net) application (`Shell/`, built in code, no XAML), on Windows
and Linux (X11). The engine renders into a native child window inside it (`EngineView`, an Avalonia `NativeControlHost`):
the Vulkan device presents to that window through `NativeWindowSurface` (an HWND, or an X11 window id), and the engine
runs as a `HostedWindow`, an `IGameWindow` the shell drives. The shell passes its pointer, key and text events to the
engine (keys by physical position, as GLFW does), refreshes the clipboard before a paste, and runs a frame with each of
its animation frames, on its UI thread. The child window takes no input of its own, so the shell gets every event.

On Linux, take the linux-x64 release, or publish the editor with `scripts/Publish-Editor.ps1 -Runtime linux-x64` (pwsh) and run
`Borealise.Engine.Editor <project>`; it carries its runtime and needs the .NET SDK for scripts, a Vulkan driver and X11 (or
XWayland). Verified on Ubuntu 26.04 under Xvfb with Mesa's software Vulkan (lavapipe). There is no browser module
there (CefSharp is Windows only); Show in File Manager opens the folder with `xdg-open`, and VS Code is found as `code`
on PATH.

The shell has (`EditorApp.Shell.cs` is the editor's side: its state, menus and commands, run at the start of the next
frame):

- **Menus** (`ShellMenu`): File, Edit, GameObject, Build, Tools, Window, Help, from the same `TopMenu` lists as the
  native and ImGui menu bars, filled when each opens.
- **Toolbar** (`ShellToolbar`), in groups: Save (lit while the scene has unsaved changes); Undo and Redo (their
  action on hover); the scene tools Hand, Move, Rotate and Scale, in 2D also Rectangle; in 3D, Pivot or Center, Global or Local and snapping;
  Play, Pause and Step with the play time; on the right the build's and the scripts' state, Recompile, and the layout
  switch: the test layout keeps only the Scene and Game tabs with Play, Pause and Step, for trying the game; a second
  click brings the docks, menus and editors back as they were.
- **Room** (`ShellFit` in Editor.Services, used by `ShellWindow.Layout.cs`): the scene keeps 480x240 before anything folds. Each panel has a wish (what the
  user dragged or folded, `PanelWishes`, the only thing saved) and what it gets in this window. It is worked out at the start and when the window changes its size, never
  during Play; after Stop it catches up. Window → Reset Layout clears the wishes.
- **Bars** (`Shell/Docking/ToolBar`): every bar of tools is one row. `ToolFit` narrows its fields, then hides by rank; what is hidden is in the menu under », made
  from the controls themselves. Save, Undo, Redo and Play have the rank that never hides. A new tool on a bar needs a rank and, if it is not a button, a word or a menu.
- **Side tabs** (`Shell/Docking/SideTabs`) down the left edge: Structure, Extensions and Profiler, their names turned
  on their side; a click shows that panel beside them. Its edge, like the one of Properties, is dragged to make it wider
  or narrower; until then both follow the window's width (`SideGrip`). Tabs stay on one row, the wheel scrolls them and a » lists those out of sight (`TabRow`).
- **Status line** (`StatusBar`): the open scene, and the last message logged (its level as an icon, cut with "…" where the window ends, the whole message on hover).

- **Properties** (`Shell/Properties`), docked on the right: the selected object's name and active switch, a search
  over the rows (`PropertySearch`: a component's name shows all of it, else only the rows that match; it opens folded ones while it lasts), a category per component (Transform first) and Add Component (`ComponentPicker`): a list in groups, the
  project's own scripts first, each with the first sentence of its class's documentation (the engine's is embedded in the
  editor). Its search field has the keyboard: Enter adds the first one found, the arrows choose another. A name nothing has
  makes a new C# component, opens it and adds it to the object once it has compiled. Numbers are typed (Enter or leaving
  the field applies, Escape puts the value back) or scrubbed by dragging the row's name; vectors show X, Y and Z in
  red, green and blue; colors are a swatch, which opens a picker, and `#RRGGBBAA`. Resting the mouse on a name shows what its author wrote above the
  field (`///`). Settings within settings, also in lists, unfold. Each edit goes through the member's checks and is one undo
  step. Object, component and asset references are drop-downs listing, when opened, the scene's objects that fit or
  the assets of the member's type (a model by each mesh); an object can also be dragged onto one from Structure. A component's header has
  its enabled switch and a menu (the dots, or a right click): Copy, Paste values, Paste as new, Move up, Move down, Reset to defaults,
  Edit script, Remove. With several objects selected it goes to the same component of each. A component whose script is gone says why
  (compiling, does not compile, renamed, deleted, not a part of this project) and keeps its values; Use another script offers the likeliest
  first and changes every such component of the scene in one undo step, Create it writes a script with fields for the kept values.

- **Structure** (`Shell/Structure`), a side tab: under the scene's name (the playing copy's in Play Mode) its objects
  as a tree, the objects kept with DontDestroyOnLoad under their own header, with three switches per row,
  shown on hover or while on: the eye hides the object and its children in the Scene view (the Hierarchy's eye), the
  lock keeps them from being picked there, the pin lists the object at the top of the tree. All three are per user,
  saved with the scene visibility in `Library/Editor`, and never change the scene. The search keeps the matching
  objects and the parents that lead to them. A click selects (when the button comes up, so that a row can be dragged to Properties), Ctrl+click adds or takes out,
  Shift+click selects every row in between; dragging one of several selected rows moves all of them. A right click offers the Hierarchy's Create entries (as a
  child) and everything the Scene view's menu has (`EditorApp.ObjectMenu.cs` builds both); Delete deletes the selection while the tree has focus. Dragging (`StructureDrag`) changes parent and order: the middle quarters of a row are "into it", its ends "between", with a line
  at the depth it lands in; `TreeOrder` (Editor.Services) does the move, for several objects in tree order (one undo step; never under itself or its children, and no step when nothing
  changed). Only rows that show something else are made anew (`StructureLook`, `RowChanges`), at most four times a second in Play, so an open menu stays. A selection made elsewhere is revealed when `Selection.Version` changes.

- **Assets in Properties** (`Shell/Properties/AssetView`): a selected asset shows its identity, import status,
  facts, a texture's image and import settings (Apply / Revert), Open / Instantiate / Edit by type, and its references
  both ways. A material shows its editor (`MaterialEditor`): the preview sphere (rendered by the engine and read back
  a few times a second, `MaterialInspector.Shell.cs`), undo and redo, shader, render settings and properties with
  texture slots and Reset; edits are saved once they settle. A model shows its editor (`ModelEditor`): Add to scene,
  the preview (read back the same way; drag to orbit, wheel to zoom), import settings and levels of detail with Apply
  and Revert, material remaps and Extract, textures, contents, relinking renamed meshes, and the last report.
- **Component tools** (`Shell/Properties/Tools`): under a component's rows in Properties, what the ImGui Inspector
  offered beyond its members: the tile palette (cut from the sheet's file), blend shape sliders, a browser surface's
  checks and live state, a mixer's groups, and a particle system's editor (preview, presets, asset, every module; curves as
  graphs and gradients as bars, keys dragged, added with a double-click, removed with a right-click), and a WorldTerrain's tools (palette, undo and redo, brush
  settings, the selected element or cut point with textures, UVs and presets, world settings, history; a dragged
  value is recorded once it settles). The project's extension inspectors draw their sections there too, and its
  editor windows open as inner tabs of the Extensions side tab, both through `Shell/Extensions/AvaloniaEditorGui`
  (the extensions' `IEditorGui` drawn with Avalonia controls, kept between passes so focus and typing survive).
- **Centre tabs** (`Shell/Docking/CenterTabs`): "Scene" has the engine draw the Scene view (2D or 3D) over the whole surface (grid,
  selection and gizmos are drawn by the engine; mouse, wheel and keys come from the surface; assets dragged from
  Project drop there; a 3D view's overlays go into its own target). Over it the Scene bar (`Shell/Docking/SceneBar`) has the view's
  switches: gizmos, snapping to objects, collider shapes, arranging and zoom in 2D; lighting, audio, skybox, animated materials, hidden objects, grid, gizmos, snap
  increments, camera settings, axis views (Right, Top, Front...; in place of the navigation gizmo) and the main camera
  in 3D; "Game" has the engine draw the game's view over the whole surface, without ImGui (Play brings it forward,
  Stop goes back to the tab before; the game takes keys while the surface has focus, and then none of the editor's shortcuts run in it: `EditorApp.GameHasKeys`); beside it the shell's own editors, those with an open file or chosen from the + (`CenterTabs.HasTab`). The Script Editor (`Shell/Code`) uses AvaloniaEdit: a tab
  per file, line numbers, the colours of `SyntaxHighlighter` by extension (`CodeColors`; every colour is tested to be readable, `Contrast`),
  Ctrl+S, problems that jump to their line, the project's C# files and templates. Opening a script brings it
  forward; `--edit <file>` opens it there whatever the external-editor preference. The Animator (`Shell/Animator`)
  edits a `.brlsanimator` controller: parameters on the left, the graph (drag nodes, middle or Alt+drag pans,
  right-click to add states, make transitions, set the default or delete; Delete removes a transition) and the
  selected state's or transition's inspector with its conditions. Opening a controller brings it forward; each
  finished edit is one undo step (Ctrl+Z, Ctrl+Y; Ctrl+S saves). The UI Editor (`Shell/UIEditor`) edits a `.brlsui`
  layout: the element tree with add, duplicate, delete and reorder, the preview at a chosen resolution (rendered by
  the engine and read back after a change, five times a second at most, while the tab shows, `UIEditorPanel.Shell.cs`; `UIPreview` is the mouse, `UIPlacement` the maths) and
  the inspector (name, text, font, properties, data bindings, style and state styles; nullable styles are typed or
  set to "(default)").
- **Bottom dock** (`Shell/Docking`): tabs under the engine's view, resized by the splitter above them. Each is a
  `ShellPanel` that replaces the ImGui window of the same name (`EditorApp.ShellOwned`: the editor leaves those out
  and its layouts make no room for them; a saved layout that still docks one is rebuilt). Only the tab shown follows
  the editor. **Project** (`Shell/Assets`): the path to the folder shown, the tree of Assets and the C# scripts
  project, the folder's entries (textures with their image); click to inspect, double-click to open, right-click for
  Create (folders too), Show in File Manager, Copy Path, Rename (the extension stays), Reimport, Delete, Build content bundle
  and the text-file actions (`Panels/ProjectActions`, shared with the ImGui panel); Enter opens, F2 renames, Delete deletes. Dragging an asset onto a folder moves it; onto the engine's view it becomes an ImGui drag
  (`EditorApp.ShellDragAsset`, an external drag source), so the Scene view and the tool inspectors take it as before.
  A prefab is made with Create > Prefab from Selection.
  The engine's frames are posted to the UI thread below input and paced by its vsync'd present, not by
  Avalonia's animation frames (which with that present ran every other vblank); the shell renders on the GPU.
  **Console** (`Shell/Logs`): clear, Info / Warnings / Errors with their counts, the filter, the levels per
  logger (saved to `Settings/logging.json`); lines in JetBrains Mono, details on hover, following new lines while
  scrolled to the bottom. The lines are `ConsoleLog`'s (Editor.Services): messages wait in a queue, and a refresh adds only what is new to the
  list, collapses what repeats within the last 100 lines and drops the oldest a tenth at a time. `LogPlaces` finds the files and lines of a message; Ctrl+C copies the selected lines with their exceptions, right-click copies all. **Profiler** (`Shell/Diagnostics`, a side tab): Pause, Save, the summary, the frame graph and each
  region's times. **Mixer** (`Shell/Mixing`): a strip per AudioMixer group and Master, as the ImGui mixer had them:
  effects (on switch, parameters on click, Move up, Remove, "+ FX"), mute, the fader (double-click for 0 dB), the peak
  hold (red after clipping, click to reset) and the stereo meter, which moves every frame in Play mode. **Script
  Debugger** (`Shell/Diagnostics`): where a script stopped, with Continue (F5) and Step (F10), its call stack and
  locals, the breakpoints outside Play mode, and each mission runner's globals, missions and coroutines; a new stop
  brings the tab to the front (`ShellPanel.WantsFront`). `--focus
  <tab>` brings a tab to the front.

- **Windows** (`Shell/Dialogs`): About, Preferences, Diagnostics Settings, Build Settings, Publish for the Browser and Import Package (with the file picker) open as the shell's own windows (`EditorApp.ShellWindows`;
  one of each, a second request brings it forward). Without the shell the ImGui windows open instead.
- **Keys.** The engine's view hears its own; in a panel the menus' shortcuts run through `ShellMenu.RunShortcut`, except that
  undo and the clipboard keys belong to a text field while it has the keyboard. A value typed and not yet entered is applied
  before a shortcut or a toolbar button runs (`ShellWindow.CommitTyped`), so Ctrl+S saves it. In Structure, F2 renames, the
  arrows select and fold, and Delete deletes. Play, Pause and Next Frame (the P keys) always run in the window, never in the engine's view.
- **The last time** (`ShellWindow.Memory.cs`, `EditorApp.Workspace.cs`, `WorkspaceMemory` in Editor.Services): the window's place and the
  panels' sizes are set before it shows; the files open once the first scene is there, with the tabs held still
  (`CenterTabs.Quiet`), and only then is anything written, every three seconds when it changed and at the end. A tool
  that opens files says which with `ShellPanel.OpenFiles` and takes them back in `Reopen`. Nothing is read or written for `--frames` runs; `--edit` and `--focus` leave the tabs alone.
- **Playing.** The view is a native window, so the sign is a frame around it. `KeptChanges` (Editor.Services) holds the kept components as saved
  values and rewrites the scene with them at Stop. `GameScreen.Fit` says how the game is drawn into the view, and turns the mouse
  into the game's window; a phone sets `Camera.PixelsPerPoint` and the UI's scale as the device would.
- **Unsaved files.** Scripts, animators and layouts open in the tabs are not part of the scene: closing their tab, opening
  another document in it, Play, a build and closing the editor ask about them first (`EditorApp.Drafts.cs`; a new tab that
  holds files adds itself to `ShellDrafts`), then about the scene. Enter saves. Play after such a save waits until the
  scripts have compiled; when they do not, the Console says so and it does not start.

The shell no longer shows the ImGui workspace: the selection's position is edited in Properties and the snap steps in
the Scene bar. Values Properties cannot edit (dictionaries, classes without a parameterless constructor) are shown read-only. `--classic` runs the ImGui workspace alone in a GLFW window instead. On Windows the editor needs
its `app.manifest` (Windows 10, per-monitor DPI): without the supported OS list, the child window cannot be created.

## ImGui integration

- **Rendering:** ImGui renders through `IGraphicsDevice`, not raw Vulkan. `ImDrawVert` has exactly the `SpriteVertex` layout, so the built-in sprite shader and alpha blend are reused. Clip rects map to the new `DrawCommand.Scissor`, and geometry is uploaded through the new dynamic index buffer.
- **Textures:** any texture shown in the UI is registered with the ImGui renderer and gets an id. Scene and Game views are render targets that follow their panel's size under a stable id.
- **Input:** the engine's `InputState` edges are forwarded as ImGui events. Typed characters were added to `InputState` for this.
- **Menu bar:** on Windows, File / Edit / GameObject / Build / Window are a native Win32 menu (`NativeMenuBar`) on the
  window. Each menu is built when it opens, so enabled and checked states are current. A chosen item runs at the start
  of the next frame. Alt+letter opens a menu. Alt alone does not, because Alt + drag orbits the 3D Scene view.
  Elsewhere the same menus (`MenuEntry` lists) are drawn as an ImGui menu bar.
- **Layout:** docking is enabled. ImGui.NET doesn't wrap the DockBuilder API, so the default layout is built through P/Invoke calls into the bundled `cimgui` library. Window → Reset Layout rebuilds it.
- **Layout file:** stored per project in `Library/Editor/layout.ini`. `Library/` is gitignored. Windows are saved under
  stable ids (`###Hierarchy`), so their icon titles can change; layouts saved before the icons are migrated on load.
- **Font:** the ImGui panels use [JetBrains Mono](https://www.jetbrains.com/lp/mono/) 2.304 Regular (SIL OFL 1.1,
  kept with the debug UI in `src/Engine/Borealise.Engine.DebugUI/Resources/Fonts`, copied beside the editor as
  `Resources/Fonts/JetBrainsMono-Regular.ttf` with its licence; `EditorFonts`), for text and
  code alike, so the panels look the same on every system. Without the file they fall back to the system font.
- **Icons:** [Lucide](https://lucide.dev) 1.69.0 (ISC, `src/Editor/Borealise.Engine.Editor/Resources/Fonts/lucide.ttf`, embedded in the
  editor assembly) is merged into the editor font. Every glyph can go in any label (`$"{Icons.Save}  Save"`). `Icons.cs` lists the ones
  in use. To add one, find its name at lucide.dev and its codepoint in the `lucide-static` package's
  `font/codepoints.json`. Toolbars use `Gui.IconButton(icon, tooltip, active)`: a square button with the tooltip on
  hover. Dialog buttons (Save, Cancel) stay text.

## The classic workspace

`--classic` runs the editor's first workspace, drawn with ImGui in a window of its own. The shell has replaced it; it stays for
finding out whether a fault is the shell's.

| Panel | Features |
|---|---|
| Toolbar | Play/Stop, Pause/Resume, Step; play time. **Layout** (as Unity's): the built-in arrangements Default, 2 by 3, Tall and Wide; layouts you saved; **Save Layout...** (a name; kept in the project's `Library/Editor/Layouts`), **Delete Layout** and **Reset All Layouts**. Ctrl+P toggles Play. Script status (compiling / N components / N errors) and Recompile; see [C# scripting](../engine/csharp-scripting.md). |
| Hierarchy | Tree in sibling order, with tree lines and striped rows. The **eye** in the left gutter (on hover, and always for hidden objects) hides an object and its children in the Scene view only: they are not drawn or picked there, the scene file and the game are unchanged, and the Scene toolbar can show them anyway. Visibility is per user, in the project's `Library/Editor/scene-visibility.json`. Each row's icon shows what the object is: camera, light, renderer, audio, UI, physics, a script, a folder (an empty object with children), or a warning for a missing component. Icons on the right show its other components (their names on hover). Click to select; drag onto an object to reparent (world position kept) or onto empty space to move to root. **+** or right-click (or the GameObject menu) creates Empty, Header, Sprite, Camera, a 3D Object (each primitive) or a Light (directional, point, spot, ambient), or deletes. Search filters by name into a flat list. **Hierarchy Style** (right-click) adds a `HierarchyStyle` component: a colored label (a marker and a fill, or a gradient) or a section header (a full-width bar with the name centered). Edit its color in the Inspector. Games load it and ignore it. |
| Inspector | For assets: identity, import status, facts, preview, texture import settings (Apply reimports and refreshes every view), the material editor, the [model inspector](../engine/models.md#model-inspector) (preview, import settings, extract and remap materials and textures), references and referenced-by. For objects, laid out like Unity's: a header with the object's icon, active toggle and name; then a foldout per component (icon, enabled toggle, name, and a ⋮ menu, also on right-click, with Remove Component). Rows have the label on the left and the value on the right: numbers, ints, bools, strings, enums, vectors as X/Y/Z fields, colors as swatches (click for a picker), asset paths (drop from Project), object fields for GameObject/component references (drop from Hierarchy; right-click to clear) and asset references (drop from Project, or the ⊙ picker / right-click to choose an asset of the right type or clear it). Add Component lists the registry. Missing components show their type id and data read-only. |
| Scene | Laid out like Unity's Scene view; 3D projects edit in the 3D view and 2D projects in the 2D view ([project profiles](../engine/project-profiles.md)). The **tool palette** floats over the view's top-left corner: Hand (Q, left drag pans), Move (W), Rotate (E), Scale (R). The **toolbar** holds, in 3D, Pivot / Center (the handles at the object's pivot or at its bounds center; in Center, rotate and scale turn and scale the object about that center) and Global / Local handles; and, in 3D: snapping (on: snaps without Ctrl, Ctrl moves freely; the arrow sets move, rotate and scale increments); Lighting (off: a light from the camera replaces the scene's lights in this view); Audio (plays the edit scene's looping, play-on-start audio sources in the editor, heard from the Scene view camera; off, in Play Mode or in another scene they stop); Effects (skybox and animated materials, each switchable from its arrow; off, `uTime` materials stay at time 0); hidden objects (shows the objects hidden with the Hierarchy's eye); grid; gizmos (light and camera icons, selection bounds); scene camera settings (field of view, fly speed, orthographic). The **orientation gizmo** (top right, Blender's with Unity's label): click an axis to look along it (click it again for the opposite side), drag it to orbit, and click the label to switch Persp / Iso. Beside it, as in Blender: drag the magnifier to zoom, drag the hand to pan, and the camera button aligns the view with the scene's main camera. **3D:** the scene through the game's renderer (lights, shadows, skinned models) with a ground grid. Alt + left drag orbits, middle drag pans, right drag looks around and WASD/QE fly (Shift faster), wheel zooms, F frames the selection. Click picks the nearest mesh triangle, or a light or camera icon. W/E/R: move (axis arrows and plane squares), rotate (rings) and scale (local axes, center square for uniform). Ctrl (or the snapping toggle) snaps to the toolbar's increments: by default 0.5 units, 15 degrees and 0.1 scale. Models dropped into the view land on the ground plane. **2D:** editor camera: right or middle drag pans, wheel zooms at the cursor, F frames the selection. Click picks the topmost sprite (or empty object). W/E/R switch between move, rotate and scale gizmos. Delete removes the selection. Dropping a texture creates a sprite sized by its pixels-per-unit setting; dropping a prefab instantiates it at the cursor (also works onto Hierarchy nodes as a child). Draws the grid with axes, camera frames and the selection outline. |
| Game | The active scene through its main camera. While playing, keyboard and mouse reach the game only when this panel has focus; mouse coordinates are relative to the panel. |
| Project | Asset browser with type tags, texture thumbnails and failed imports in red (the tooltip shows why). Click an asset to inspect it, double-click a scene to open it. Drag assets onto fields, the Scene view or the Hierarchy (a model becomes a GameObject hierarchy, see [models](../engine/models.md)); drag them onto a folder to move them. Drag a GameObject from the Hierarchy here to create a prefab. Right-click for Rename, Reimport and Delete; Delete warns about assets that reference it. Changes made outside the editor are picked up every 2 s. In the Avalonia shell `TileGrid` draws only the tiles in view (`TileLayout`, `PickedFiles`), `Thumbnails` makes their pictures in the background and keeps the last 600 in memory, `FileImport` and `ProjectFiles` copy and move files, and `AssetField` with `AssetDrop` takes a dragged file. `ProjectSettingsDocument` is the project file behind Project Settings. |
| Tools | Windows from the project's editor code ([editor extensions](extensions.md)), by their menu paths. **File > Import Package...** adds an [editor package](packages.md) (an SDK, a kit) to the project. |
| Console | Log with Info/Warning/Error filters and counts. Hover an entry to see its exception. It follows new output only while scrolled to the bottom. |
