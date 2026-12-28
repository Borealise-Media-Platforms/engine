# Editor

```bash
dotnet run --project src/Editor/Borealise.Engine.Editor -- samples/SceneDemo   # compiles and loads the project's C# scripts
```

| Argument | Meaning |
|---|---|
| `<project>` | Project directory or `.brlsproj` file. Opens the startup scene. |
| `--play` | Enters Play Mode on start. |
| `--gpu-validation` | Enables the Vulkan validation layer (when installed) and logs its messages. |
| `--select Name`, `--frames N`, `--screenshot out.png` | For automation: select an object (or an asset by path), then exit after N frames and save a screenshot. |

## Projects

| Project | Role |
|---|---|
| `Borealise.Engine.Editor.Services` | UI-free editor logic: `EditorSession` (scene file, dirty state, atomic save), `Selection`, `PlayModeController`, `MemberInspector`, `SceneEditing` (picking, delete), `TransformGizmo` (hit testing, drag math, drawing). It is unit-tested and must not reference ImGui; an architecture test enforces this. |
| `Borealise.Engine.Editor` | Executable: ImGui backend, docked workspace, panels, dialogs. |
| `Borealise.Engine.Editor.Extensions` | The API projects extend the editor with: windows, Tools menu items, inspector sections ([editor extensions](extensions.md)). Engine-only dependencies, no ImGui. |

This replaces the nine Editor projects in the original proposal. They would have shared one ImGui context and the same services, so the only boundary that adds value is UI versus logic. Panels are folders in the exe.

## Shell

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
- **Side tabs** (`Shell/Docking/SideTabs`) down the left edge: Structure, Extensions and Profiler, their names turned
  on their side; a click shows that panel beside them. Its edge, like the one of Properties, is dragged to make it wider
  or narrower; until then both follow the window's width (`SideGrip`). Tabs stay on one row, the wheel scrolls them (`TabRow`).
- **Status line** (`StatusBar`): the open scene, and the last message logged (its level as an icon, the whole message on hover).

- **Properties** (`Shell/Properties`), docked on the right: the selected object's name and active switch, a search
  over the rows, a category per component (Transform first) and Add Component (`ComponentPicker`): a list in groups, the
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
  child) and everything the Scene view's menu has (`EditorApp.ObjectMenu.cs` builds both); Delete deletes the selection while the tree has focus. Dragging a row onto another makes it that object's child, below the rows moves it to the root
  (one undo step; never under itself or its children).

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
  Stop goes back to the tab before; the game takes keys while the surface has focus); beside it the shell's own editors. The Script Editor (`Shell/Code`) uses AvaloniaEdit: a tab
  per file, line numbers, highlighting by extension (mission scripts as JavaScript, recoloured for the dark theme),
  Ctrl+S, problems that jump to their line, the project's C# files and templates. Opening a script brings it
  forward; `--edit <file>` opens it there whatever the external-editor preference. The Animator (`Shell/Animator`)
  edits a `.brlsanimator` controller: parameters on the left, the graph (drag nodes, middle or Alt+drag pans,
  right-click to add states, make transitions, set the default or delete; Delete removes a transition) and the
  selected state's or transition's inspector with its conditions. Opening a controller brings it forward; each
  finished edit is one undo step (Ctrl+Z, Ctrl+Y; Ctrl+S saves). The UI Editor (`Shell/UIEditor`) edits a `.brlsui`
  layout: the element tree with add, duplicate, delete and reorder, the preview at a chosen resolution (rendered by
  the engine and read back a few times a second while the tab shows, `UIEditorPanel.Shell.cs`; `UIPreview` is the mouse, `UIPlacement` the maths) and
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
  scrolled to the bottom; Ctrl+C copies the selected lines with their exceptions, right-click copies all. **Profiler** (`Shell/Diagnostics`, a side tab): Pause, Save, the summary, the frame graph and each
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
  arrows select and Delete deletes.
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
- **Layout:** docking is enabled. ImGui.NET doesn't wrap the DockBuilder API, so the default layout is built through P/Invoke calls into the bundled `cimgui` library. Window â†’ Reset Layout rebuilds it.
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

## Panels

| Panel | Features |
|---|---|
| Toolbar | Play/Stop, Pause/Resume, Step; play time. **Layout** (as Unity's): the built-in arrangements Default, 2 by 3, Tall and Wide; layouts you saved; **Save Layout...** (a name; kept in the project's `Library/Editor/Layouts`), **Delete Layout** and **Reset All Layouts**. Ctrl+P toggles Play. Script status (compiling / N components / N errors) and Recompile; see [C# scripting](../engine/csharp-scripting.md). |
| Hierarchy | Tree in sibling order, with tree lines and striped rows. The **eye** in the left gutter (on hover, and always for hidden objects) hides an object and its children in the Scene view only: they are not drawn or picked there, the scene file and the game are unchanged, and the Scene toolbar can show them anyway. Visibility is per user, in the project's `Library/Editor/scene-visibility.json`. Each row's icon shows what the object is: camera, light, renderer, audio, UI, physics, a script, a folder (an empty object with children), or a warning for a missing component. Icons on the right show its other components (their names on hover). Click to select; drag onto an object to reparent (world position kept) or onto empty space to move to root. **+** or right-click (or the GameObject menu) creates Empty, Header, Sprite, Camera, a 3D Object (each primitive) or a Light (directional, point, spot, ambient), or deletes. Search filters by name into a flat list. **Hierarchy Style** (right-click) adds a `HierarchyStyle` component: a colored label (a marker and a fill, or a gradient) or a section header (a full-width bar with the name centered). Edit its color in the Inspector. Games load it and ignore it. |
| Inspector | For assets: identity, import status, facts, preview, texture import settings (Apply reimports and refreshes every view), the material editor, the [model inspector](../engine/models.md#model-inspector) (preview, import settings, extract and remap materials and textures), references and referenced-by. For objects, laid out like Unity's: a header with the object's icon, active toggle and name; then a foldout per component (icon, enabled toggle, name, and a â‹® menu, also on right-click, with Remove Component). Rows have the label on the left and the value on the right: numbers, ints, bools, strings, enums, vectors as X/Y/Z fields, colors as swatches (click for a picker), asset paths (drop from Project), object fields for GameObject/component references (drop from Hierarchy; right-click to clear) and asset references (drop from Project, or the âŠ™ picker / right-click to choose an asset of the right type or clear it). Add Component lists the registry. Missing components show their type id and data read-only. |
| Scene | Laid out like Unity's Scene view; 3D projects edit in the 3D view and 2D projects in the 2D view ([project profiles](../engine/project-profiles.md)). The **tool palette** floats over the view's top-left corner: Hand (Q, left drag pans), Move (W), Rotate (E), Scale (R). The **toolbar** holds, in 3D, Pivot / Center (the handles at the object's pivot or at its bounds center; in Center, rotate and scale turn and scale the object about that center) and Global / Local handles; and, in 3D: snapping (on: snaps without Ctrl, Ctrl moves freely; the arrow sets move, rotate and scale increments); Lighting (off: a light from the camera replaces the scene's lights in this view); Audio (plays the edit scene's looping, play-on-start audio sources in the editor, heard from the Scene view camera; off, in Play Mode or in another scene they stop); Effects (skybox and animated materials, each switchable from its arrow; off, `uTime` materials stay at time 0); hidden objects (shows the objects hidden with the Hierarchy's eye); grid; gizmos (light and camera icons, selection bounds); scene camera settings (field of view, fly speed, orthographic). The **orientation gizmo** (top right, Blender's with Unity's label): click an axis to look along it (click it again for the opposite side), drag it to orbit, and click the label to switch Persp / Iso. Beside it, as in Blender: drag the magnifier to zoom, drag the hand to pan, and the camera button aligns the view with the scene's main camera. **3D:** the scene through the game's renderer (lights, shadows, skinned models) with a ground grid. Alt + left drag orbits, middle drag pans, right drag looks around and WASD/QE fly (Shift faster), wheel zooms, F frames the selection. Click picks the nearest mesh triangle, or a light or camera icon. W/E/R: move (axis arrows and plane squares), rotate (rings) and scale (local axes, center square for uniform). Ctrl (or the snapping toggle) snaps to the toolbar's increments: by default 0.5 units, 15 degrees and 0.1 scale. Models dropped into the view land on the ground plane. **2D:** editor camera: right or middle drag pans, wheel zooms at the cursor, F frames the selection. Click picks the topmost sprite (or empty object). W/E/R switch between move, rotate and scale gizmos. Delete removes the selection. Dropping a texture creates a sprite sized by its pixels-per-unit setting; dropping a prefab instantiates it at the cursor (also works onto Hierarchy nodes as a child). Draws the grid with axes, camera frames and the selection outline. |
| Game | The active scene through its main camera. While playing, keyboard and mouse reach the game only when this panel has focus; mouse coordinates are relative to the panel. |
| Project | Asset browser with type tags, texture thumbnails and failed imports in red (the tooltip shows why). Click an asset to inspect it, double-click a scene to open it. Drag assets onto fields, the Scene view or the Hierarchy (a model becomes a GameObject hierarchy, see [models](../engine/models.md)); drag them onto a folder to move them. Drag a GameObject from the Hierarchy here to create a prefab. Right-click for Rename, Reimport and Delete; Delete warns about assets that reference it. Changes made outside the editor are picked up every 2 s. |
| Tools | Windows from the project's editor code ([editor extensions](extensions.md)), by their menu paths. **File > Import Package...** adds an [editor package](packages.md) (an SDK, a kit) to the project. |
| Console | Log with Info/Warning/Error filters and counts. Hover an entry to see its exception. It follows new output only while scrolled to the bottom. |

## Working with several objects

- **Selecting (2D):** drag a frame from an empty spot in the Scene view. It catches every sprite it touches, except those larger than the frame in both directions (a sky behind the coins). Objects without a sprite are not caught; select those in Structure. Ctrl or Shift held at the press adds to the selection.
- **3D:** Ctrl+click and Shift+click add objects or take them out. There is no frame selection in 3D.
- **Moving:** drag any selected object, or its handles, and the others move, turn and scale along. The arrow keys nudge the selection by 0.1 in 2D, with Shift by 1, and by the snap step while snapping is on.
- **Snapping (2D):** the magnet in the toolbar snaps to the grid; Ctrl held during a drag does the opposite of the magnet. The steps are in the Scene bar (0.5 units, 15 degrees, 0.1 scale at first).
- **F** zooms the Scene view to the selection. Copy, Cut, Paste, Duplicate and Delete act on all selected objects, as one undo step.
- **Properties** shows the components that all selected objects have, with the values of the one selected last. A change goes to all of them; in Transform only the numbers that changed do, so setting X keeps every object's own Y. Lists are changed on the shown object only.

`Selection`, `GroupDrag` and `SceneEditing.InFrame` in `Editor.Services` hold the logic.

## The 2D scene

- **Right click** opens a menu for what is under the mouse; dragging with the right button still pans. On something not selected it selects that first; on the selection, or on a gap inside it, it is about the selection; on an empty place it offers Create here and Paste here. Where several things lie on each other, Select lists them all from the top, locked ones too.
- **Groups:** Ctrl+G puts the selection in a new group in its middle and asks for a name; nothing moves. Ctrl+Shift+G dissolves it. A click takes the whole group, a double-click goes one level in, Escape comes out one level. Parts can still be selected in Structure. A group can hold components, so "a door" is a group with a script. An ordinary parent is not a group: a click there takes the part, as before. A group that was stretched and turned gives its parts back as near as a turn and a scale can; the Console says so when something slants.
- **Rectangle tool (T):** drag a corner or an edge. A sprite changes its Size, with the box and circle colliders on the same object; an object that is only a collider changes the collider; a group, a tilemap or a parent changes its scale. Shift keeps the proportions, Alt keeps the middle in place. Several objects share one box. The Scene bar shows the size.
- **Snapping to objects:** a dragged object, corner or edge holds to the edges and middles of what is around it and of the main camera's frame, and pink lines show to what. The Scene bar switches it; Alt lets go while held. Shift moves along one axis. The grid has the word while it is on.
- **Order:** Ctrl+PageUp and Ctrl+PageDown pass the next thing that overlaps, with Shift to the very front or back. Only the selected objects' Sorting Order changes, and a group's parts keep their order.
- **Align and Distribute** (menu, or the Scene bar) go by outlines. Align works from two objects, Distribute from three.
- **Collider shapes:** the button in the Scene bar, or "Edit collider shape" in the menu, puts the handles on the selected objects' Box and Circle Collider 2D. A tilemap's collider comes from its tiles.
- **More keys:** V is Move too, F2 renames, Ctrl+A selects everything that shows and is not locked.

`ObjectGroups`, `DrawOrder`, `Arrange`, `NeighbourSnap`, `RectTool`, `BoxResize` and `ColliderShapes` in `Editor.Services` hold the logic; `RectTool`, `NeighbourSnap` and `Arrange` know only rectangles, so another view can use them.

## Tiles, sprite sheets, prefabs and lists

- **Tiles:** select a Tilemap and choose a tile in Properties. Brush paints cell by cell, Rectangle fills what you drag (Shift does the same with the other tools), Fill replaces the tiles that touch and look alike, or fills a place closed off by tiles. Ctrl erases with each of them. I, or Alt+click, takes the tile under the mouse. B turns painting on and off. Auto tiles have buttons above the sheet and fit their edges ([tilemaps](../engine/tilemaps.md)). Files of Aseprite, Tiled and LDtk in Assets are imported whenever they change ([importing art](../engine/importing-art.md)).
- **Sprite sheets:** a Sprite Renderer shows its texture cut into cells. Set the cell size and click a cell to show only it. Ctrl+click cells in order and press "Make an animation": it is saved in `Assets/Animations` and put on the object.
- **Prefabs:** "Make a prefab" in an object's menu saves it in `Assets/Prefabs`. Its copies have blue names and a bar in Properties: Apply to all, Revert, Unlink. See [prefabs](../engine/assets.md#prefabs).
- **Lists:** arrays and lists of numbers, texts, colors, assets, objects and the like are edited in Properties, and so are lists of your own classes: the plus adds an entry, the cross removes one.

## Scene files and unsaved changes

- **Saving:** Ctrl+S saves; a scene that was never saved prompts for a path relative to Assets. Writes go to `*.tmp` and are then swapped in, so a crash cannot truncate the scene.
- **Unsaved changes:** New, Open and Exit (including closing the window) ask Save / Don't Save / Cancel while the scene has unsaved changes.

## Undo and redo

- **Keys and menu:** Ctrl+Z undoes, and Ctrl+Y or Ctrl+Shift+Z redoes. The **Edit** menu names the step, for example "Undo Move" or "Redo Paint Tiles". In a text field, Ctrl+Z belongs to the field.
- **How it works (`UndoHistory`, Editor.Services):** each step is a snapshot of the edit scene, serialized exactly as it is saved, so every kind of edit is undoable.
  - Covered: transforms, gizmos, component properties, adding and removing components, create, delete, rename, reparent, prefab instances and tile painting.
  - New features need no per-command undo code.
- **Grouping:**
  - Edits are grouped until no mouse button is held and no widget is active. A whole gizmo drag, a dragged or typed number, or a tile stroke is therefore **one** step.
  - Setting a value to what it already was makes no step.
- **What is kept:** restoring keeps the scene file and the selection (by object id), and the history holds the last 100 steps.
- **Unsaved state:** undoing back to the saved state clears the unsaved `*` mark.
- **When it is cleared:** opening or creating a scene clears the history.
- **Play Mode:** undo is off while playing, because Play Mode edits are discarded on Stop anyway.

## Runtime diagnostics in Play Mode

The game's debug interface runs inside the Game view during Play Mode, with its own ImGui context: the HUD (F1), profiler (F2), console (F3), debug drawing (F4), warnings (F5) and all windows (F6). The Game view must have focus for these keys. Its draw counts are the game's own; the Scene view and the editor UI are not included. The editor's Profiler panel and the game's diagnostics share one profiler.

**Window â†’ Diagnostics Settings** edits the project's `diagnostics` section: debug UI toggles, keys, the HUD's look, budgets and thresholds, and which windows and metric providers exist. Changes apply from the next Play. **Save to project** writes them into the `.brlsproj`, so exported Debug builds use them too. See [Runtime diagnostics](../engine/diagnostics.md).

## Script Editor

The Script Editor is docked next to the Scene and Game views.

- **Opening files:** double-click a script or text asset in the Project panel, or press **Edit in Script Editor** in a script's inspector. Assets that open here include `.brlss`, `.json`, shaders, `.brlsanim` and `.brlsmat` (`.brlsanimator` opens in the Animator). The **C# scripts** list opens files from `Scripts/`.
- **Content bundles:** right-click a prefab in the Project panel, **Build content bundle...**: give the bundle a name, the kind the game expects (for example `borealise.world`) and the folders whose assets the game already ships (an SDK's). It is packaged in the background with what the prefab references and written to `Builds/bundles/`; the log reports the file or the problems. See [content bundles](../architecture/content-bundles.md).
- **The Project panel's Scripts root:** below Assets, the folder tree has **Scripts**, the C# scripts project (the folder of `scripts.project`, or `Scripts/`), with its subfolders; build output (`bin`, `obj`, `.vs`, `.vscode`) is hidden. Double-click a file to open it. Right-click a script there, or a script or text asset under Assets: **Open in Script Editor**, **Open in External Editor**, **Show in Explorer**.
- **Colours:** C# and `.brlss` are highlighted in VS Code's Dark+ colours, in a monospaced font (Consolas on Windows, DejaVu Sans Mono or the like on Linux: `SystemFonts`) with line numbers: keywords, control flow, types, function calls, variables, strings (C# verbatim, interpolated and raw strings across lines), numbers, comments and preprocessor lines. Shaders and JSON use the C# colours. The highlighting is lexical (no semantic analysis), so a call to a type's constructor or an attribute shows as a function.
- **Completion in C#:** a list of what can be written opens after a dot, with the first letter of a word, after `override ` (the component's events, written whole)
  and with Ctrl+Space; Enter or Tab takes the marked entry. It knows the engine, .NET and the project's other scripts as saved. The compiler behind it is the one of the
  installed .NET SDK (`SdkCompiler`), which scripts need anyway, so the editor does not ship it; without an SDK there is no list.

- **Saving:** Ctrl+S saves the file while the Script Editor has focus (and saves the scene otherwise). Tabs mark unsaved files.
- **Changes from outside:** a clean tab reloads when the file changes on disk; a tab with unsaved edits keeps them and shows a warning.
- **Checking:**
  - `.brlss` is compiled as you type; click a diagnostic to jump to its line.
  - Saving a `.cs` file triggers the usual recompile and hot reload. Its compile errors are listed under that file.
- **New files:** **+ C# component** creates `Scripts/<Name>.cs` with a component skeleton, and **+ Mission** creates `Assets/Missions/<Name>.brlss`.
- **Open externally** opens the file in the external editor at the caret's line (see below).
- **Limitations:** there is no autocomplete, held keys follow Dear ImGui's text box, and closing a tab discards unsaved edits without asking.

### External script editor

**Edit > Preferences** (saved for the user in `%AppData%\Borealise.Engine\editor-preferences.json`, not in the project):

| Choice | Opens |
|---|---|
| System default | The program Windows associates with the file type |
| Visual Studio Code | `Code.exe <project folder> --goto <file>:<line>:<column>`: the project as the workspace, so C# gets IntelliSense from the scripts project. Code.exe is found in the user or machine install or on PATH; set it when it is elsewhere |
| Custom program | Any program with an argument template: `{file}`, `{line}`, `{column}` and `{project}` are replaced (quote them yourself: `"{file}" -n{line}`) |

**Double-click opens scripts in the external editor** sends C# and `.brlss` files there instead of the Script Editor;
right-click still offers both. Hot reload works either way: saving a `.cs` file from any editor recompiles.

## UI Editor

The UI Editor edits game UI layouts (`.brlsui`, see [game UI](../ui/ui-system.md)). It is docked next to the Scene and Game views.

- **Opening layouts:**
  - Double-click a `.brlsui` asset in the Project panel, or press **Edit in UI Editor** in its inspector.
  - **Create > UI Layout** (right-click empty space in the Project panel's file list) makes a full-screen layout in the current folder and opens it.
  - `--edit Assets/UI/Menu.brlsui` opens one on start.
- **Palette** (top left). Drag a thing onto the preview, or click it to put it into the selected element; the yellow frame shows what will hold it. **Ready screens** (main menu, pause, game over, counter and bar) fill the whole layout. What their buttons do and their numbers show is chosen in the inspector, under **Shows** and **When pressed**; their action names (`play`, `resume`, `restart`, `menu`, `quit`) and data names (`points`, `health`) are there for scripts too. They are ordinary widgets: take them apart as you like.
- **Element tree** (bottom left). Click to select, drag a row onto another to put it inside, or between two to change the order; the right button opens the same menu as in the preview. **Add** puts the widget chosen in the list into the selected element, or next to it when it cannot hold others; **Duplicate**, **Delete**, **Up** and **Down** act on the selected element. The root cannot be deleted.
- **Preview** (center). It is drawn with the game's UI renderer at the chosen resolution, with real fonts and images. Everything can be laid out here with the mouse:
  - **Click** selects, **Shift+click** adds to the selection or takes away from it.
  - **Drag** moves what is selected. It catches on the edges and middles of its parent and neighbours, with a line to show it; hold **Alt** to move freely.
  - The **handles** resize. In a row, a column or a grid only the right and bottom ones are there.
  - In a row, a column or a grid a drag **changes the order**. **Place freely** in the inspector lets go of everything in that parent, where it is.
  - The **right button** opens a menu: **Add here**, Duplicate, Delete, Bring forward, Send back.
  - **Arrows** move by a pixel, with Shift by ten. **Ctrl+D** duplicates, **Delete** removes, **Esc** gives up a drag or selects the parent.
  - **Other screens** under it show the same layout on a phone (on its side and upright) and a tablet. What does not fit on one is framed in red and counted; a click edits the layout on that screen. A thing dropped near a corner or a side is tied to it, so it stays there on all of them. The sizes are those a game's window has: on a phone density-independent pixels.
- **Theme** (in the toolbar) shows the colors, corners and font of all the game's screens in place of the inspector: see [themes](../ui/ui-system.md#themes-of-a-game).
- **Inspector** (right). The scene's Properties panel makes room for it while a layout is open.
  - **Place**: nine places of the parent and three ways to fill it (full width, full height, all of it). A click sends the element there; with **Shift** it stays where it is and only follows that place on other screen sizes. The yellow cross in the preview is the place it follows.
  - **Shows** and **When pressed**: what the element shows and what a button does, chosen from lists, without a script. The first time, **Put it into the scene** adds the layout to the open scene. See [a UI without code](../ui/ui-system.md#a-ui-without-code).
  - name, text, placeholder, and font (an asset path such as `Fonts/Title.ttf`, or `asset:<guid>`);
  - every stored property of the widget, including the **Action** name that game code binds;
  - style values (a checkbox sets or clears each one), and per-state styles (hover, pressed, focused, disabled, checked).
  - **Data bindings**: one `property = name` per line (`text = score`), applied when the box loses focus. Game code sets the names with `UIDocument.Data` ([data in layouts](../ui/components.md#data-in-layout-documents)).
  - Units take `120`, `50%` or `auto`, and asset fields take a path; press Enter to apply.
- **Saving and undo:** Ctrl+S saves and Ctrl+Z / Ctrl+Y undo and redo while the window has focus. A drag or a typed value becomes one step. **Save*** marks unsaved changes.
- **Limitations:** quitting the editor does not ask about an unsaved layout.

## Conversations and Timeline

Both are described where they are used, in [telling a story](../engine/story.md). The **Conversations** tab beside the Animator opens
conversation files as a graph and lets you try them. The **Timeline** tab under the scene shows the steps of the selected object's
`Cutscene` as bars. A look at a moment goes through `EditorSession.Preview`, which puts everything back before the scene is saved,
captured for undo, copied or played.

## Animator

The Animator window edits animator controllers (`.brlsanimator`, see [animator controllers](../engine/models.md#animator-controllers)) as a graph, docked next to the UI Editor.

- **Open:** double-click a `.brlsanimator` asset in the Project panel, or press **Edit in Animator** in its inspector. **Create > Animator Controller** in the Project panel makes a new one with an Idle state. `--edit <file.brlsanimator>` opens one at startup.
- **Parameters** (left): add a float, int, bool or trigger, rename it (conditions follow), set its default, delete it (its conditions go too).
- **Graph** (middle):
  - States are nodes: the default state has an orange border. During Play Mode, a state a running `ModelAnimatorController` of this asset is in is green, with a bar showing how far it has played.
  - **Any State** is the teal node.
  - Drag nodes to move them. Middle-drag or Alt+drag pans, and **Frame** brings the nodes back into view.
  - Right-click the graph for **Add State**. Right-click a state for **Make Transition** (then click the target state), **Set as Default State** and **Delete**.
  - Click an arrow to select its transition; Delete removes it.
- **Inspector** (right): a state's name (transitions follow renames), clip, speed and looping. A transition's fade, exit time and conditions; each condition offers the comparisons its parameter's type allows.
- **Clip names:** pick a model in the toolbar to choose clips from its animations; otherwise type them.
- The toolbar shows whether the controller is valid; hover the problem count for the runtime's messages. **Ctrl+S** saves, **Ctrl+Z/Y** undo and redo while the window has focus.
- Node positions are saved under `"editor"` in the file; the runtime ignores them.

## Terrain

Terrain worlds are edited as in Unity: select the terrain and its tools appear in the Inspector, under the `WorldTerrain` component. The Scene view then places and paints with TerrainHeaven's tools. See [terrain](../engine/terrain.md) for the world itself.

**Start editing:**

- Click anywhere on a terrain's surface in the Scene view: this selects the whole terrain GameObject.
- Or select it in the Hierarchy.
- Or double-click a `.brlsterrain` asset in the Project panel: this selects the WorldTerrain of the open scene that uses it.
- Or start the editor with `--edit <file.brlsterrain>`.
- A WorldTerrain without a world gets one from **Create world asset**: `Assets/Terrain/<name>.brlsterrain`, holding a 60 Ă— 60 tile.

**Stop editing.** Select anything else: click another object, or click empty space with the Select tool. Clicks the terrain does not use (no node or surface under the Select tool, no ground under a placing tool) select what is under the mouse, as usual. Editing also stops when Play starts or the scene changes.

**Saving.** Every finished action is saved to the `.brlsterrain` file at once and recorded in the world's own history. **Ctrl+Z/Y** undo and redo it while editing; scene undo resumes when editing stops.

**Tools.** Left drag uses the chosen tool. Alt, middle and right drag still move the camera.

| Tool | What it does |
|---|---|
| Select | Click a node or surface to select it. Drag a node to move it on its height; Shift + drag moves it vertically. Ctrl + drag moves a whole element. |
| Road, River, Cut spline, Fence, Stairs | Drag from start to end on the ground plane. Ctrl curves the element, with handles at the thirds. Shift snaps the end to 45Â° steps. An end dropped on a free node of another element connects to it, as a road onto an intersection outlet. |
| Intersection, Terrain tile, Cut point | Click to place. |
| Polygon | Click the points, then press Enter to finish. Esc cancels. |
| Height | Raise, lower or smooth painted heights. Ctrl inverts raise and lower. |
| Texture | Paints the selected layer of every tile, with its shape, opacity, hardness, spacing and rotation. The layer textures and tilings are set here; drop textures from the Project panel. |
| Foliage | Scatters the checked presets (density, minimum spacing, maximum height difference). Ctrl + drag erases. Presets are edited in the same list. |
| Props | Places the chosen prop asset at its spacing, with optional random rotation. Ctrl + drag erases. Drop a model from the Project panel to add an asset; set its scale and pivot calibration, or use **Center on ground**. |

**Selected element.**

- The selected element shows its TerrainHeaven properties (sections, numbers, toggles, choices and buttons).
- **Textures and UVs** sets each group's texture (drop one from the Project panel), rotation and UV offset/scale.
- Delete removes the element. Copy / Copy properties / Paste properties, and Ctrl+C / Ctrl+V in the Scene view, paste it in front of the camera.
- **Presets** saves the element's settings under a name, applies them, or makes them the default for new elements of that type. Presets are per project, kept in `Library/Editor/terrain-presets.json`.

**Other sections.**

- **World settings:** LOD preview, LOD switch distances, sky color, enhanced visuals, day/night cycle and hour.
- **History:** click an entry to jump back to it.

## Material inspector

Selecting a `.brlsmat` in the Project panel shows it in the Inspector ([format](../graphics/materials-and-lighting.md)):

- **Preview.** A sphere drawn with the material by the engine's 3D renderer. 2D sprite materials are previewed on sprites in the scene instead.
- **Shader.** Standard, Unlit, Sprite (2D), or a custom shader: a fragment asset path and, for meshes, a vertex asset path; press Enter to apply.
- **Render settings.** Blend; cull, depth test and depth write ("Default" follows the shader); render-queue override. The values in effect are shown below them.
- **Properties.**
  - Standard and Unlit list their documented properties: colors (emission is HDR), sliders, numbers and texture slots.
  - Custom shaders list the uniforms and samplers their GLSL declares.
  - Texture slots show a thumbnail. Drag a texture onto one from the Project panel; **x** clears it, and **Reset** returns a value to the shader's default.
- **Saving.** Every edit is written to the file when it ends, so the scene and Game view update at once. **Undo**/**Redo** in the inspector step through the edits.

**Create > Material** (right-click the Project panel's file list) makes a new white Standard material in the current folder.

## Project Hub and building

- **Project Hub.** Starting the editor without a project, or **File â†’ Project Hub**, opens the hub: recent projects (right-click to remove one), New Project (choose 2D or 3D, then a template of that profile), and Open. The editor works with the project's profile only: it registers that profile's components, draws with its passes, and creates its tools (terrain tools in 3D projects), so the other profile's assemblies are never loaded. The log line "Engine assemblies loaded for this ... project" at exit lists what a session loaded. Opening a project from before profiles saves its inferred profile (keeping `<name>.brlsproj.v1.bak`); when its scenes mix 2D and 3D, the hub asks which it is. The recent list is kept in `%APPDATA%/Borealise.Engine/recent-projects.json`.
- **Build menu (`BuildController`).** Build Settings (profile, output folder), Build (Ctrl+B), Build and Run (Ctrl+Shift+B), Run Last Build, Validate Project, Open Build Folder.
  - Work runs on a background task while the editor stays usable. The toolbar shows "Building (N s)", and diagnostics go to the Console.
  - Builds use the files on disk, so unsaved scene changes are offered for saving first.
- **Publish for the Browser (`WebPublisher`, `WebPublishDialog`).** Build menu and Build Settings: makes `Builds/<name>-web.zip` of a 2D project, a ZIP that
  itch.io takes as it is (`WebZip`: `index.html` at the top, its limits checked), without a terminal.
  - Open scripts and the scene are asked about first.
  - .NET's WebAssembly tools are installed after asking (`WebTools`). When .NET belongs to the system the window gives the command
    to run instead, and on Linux it names a missing libatomic or Python before the download.
  - "Try It" serves `Builds/web` on this computer only (`LocalSite`), for as long as the editor runs.
- **Publish for Android (`AndroidPublisher`, `AndroidPublishDialog`).** Build menu: makes an APK in `Builds/android`. When Android's tools are
  missing it names them, their size and Google's licences, and installs them after the user agrees. Both windows are a `PublishDialog` over a `GamePublisher`.
- **Same pipeline.** Everything `brls` does is available here; the command line remains for automation and CI.

## Diagnostics panels

- **Profiler:** frame time and the cost of each engine region; see [profiling](../engine/profiling.md).
- **Mixer:** the active scene's AudioMixer as a mixing console with insert effects and live meters in Play Mode; see [audio](../engine/audio.md#meters-and-the-mixing-console).
- **Script Debugger:** breakpoints and stepping for `.brlss` scripts in Play Mode; see the [language reference](../scripting/language.md#debugging).
- Automation flags: `--focus <panel>` brings a panel forward, and `--break <script>:<line>` sets a breakpoint at startup. Combine them with `--play --frames N --screenshot file.png`.

## Play Mode

1. **Play** saves the edit scene to JSON in memory and loads it back into a new scene. The copy is exactly what a build would load, shares no objects with the edit scene, and keeps object ids, so the selection follows into the copy.
2. **While playing**, the copy runs on its own `GameClock` and `FixedTimestep`, which start at zero. Keys, mouse and a gamepad reach it; the gamepad is read through GLFW beside the shell's window (`HostedWindow.ReadsGamepad`). `SceneManager.LoadScene` replaces only the copy. Edits made in the panels change the copy, and the toolbar says so.
3. **Stop** unloads the copy, running `OnDisable` and `OnDestroy`. The edit scene was never started, so nothing needs restoring and the unsaved-changes flag is unchanged.

## Limitations

- **Undo/redo covers the edit scene only.** Asset changes (import settings, renames, deleted files) are not undone.
- **One selected object** at a time.
- **Scene and Game views are sized in window coordinates.** On high-DPI displays they render at logical resolution, so they are slightly soft.
- **File dialogs are in-app,** listing the project's Assets; there are no native file dialogs.
