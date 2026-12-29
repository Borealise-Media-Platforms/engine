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
| `--edit <file>`, `--focus <tab>` | Opens a file in its editor, brings a tab to the front. |
| `--classic` | The old workspace without the shell ([internals](internals.md#the-classic-workspace)). |

How the editor is built, for people who change it, is in [internals](internals.md).

## Where things are

| Place | What it is for |
|---|---|
| **Structure**, left | The scene's objects as a tree. Drag one onto another to put it inside, or between two to change the order. What you click in the scene is shown here. The eye hides an object in the Scene view, the lock keeps it from being picked there, the pin lists it at the top. Right-click for everything else |
| **Extensions** and **Profiler**, left, behind Structure | Windows of your project's own [editor code](extensions.md), and where a frame's time goes |
| **Scene** and **Game**, centre | Where you build, and the game through its main camera. The bar above the scene has the view's switches: grid, snapping, collider shapes, and in 3D lighting, axis views and the camera; the one above the game its [screen size](#the-games-screen) and mute |
| **Script Editor**, **Animator**, **UI Editor**, **Conversations**, **Tile Set**, **Sprite Cutter**, **Sprite Animation**, **Input**, centre | Get a tab when such a file is opened with a double-click, or when chosen from the **+** after the tabs or the **Window** menu. Each is described below, and each can have [its own window](#a-tool-in-its-own-window) |
| **Properties**, right | The selected object's components, or the selected file's import settings. **Add Component** is at the bottom: type a name nothing has and it makes a new script |
| **Project**, below | Your files, with pictures. Drag a picture, a prefab or a model onto the scene, or onto a field in Properties. Drop files from the desktop to copy them in ([more](#files)) |
| **Console**, **Timeline**, **Mixer**, **Script Debugger**, below | [What went wrong](#console), cutscenes, sound groups, and a stopped mission script |

The toolbar has saving, undo, the scene tools and Play (which shows a square while the game plays: it stops it). Its layout switch leaves only Scene, Game and Play, for trying the game;
a second click brings the rest back.

What does not fit on a row of tabs or tools is in the menu under the **»** at its end; a dot on it says that a switch in there is on.

**Room for the scene.** The panels get narrower in a small window, and in a very small one the lower panel and then the left one fold to their
tabs, so that the scene keeps its place; in a larger window they are back. Click the tab in front on the left to fold that panel, or double-click beside the lower
tabs; a click on a tab opens it again. The size you drag a panel to is remembered as your wish, also while a smaller window shows less of it. Nothing folds by itself while a game plays.
**Window > Reset Layout** brings back the usual sizes; open files stay open.

While a game plays in the **Game** tab, the keys are the game's: Ctrl+D there copies nothing in the scene. Ctrl+P, and the other Play keys, still work.
Click a panel to give the keys back to the editor.

| Keys | |
|---|---|
| Ctrl+P | Play and stop |
| Ctrl+S | Save. In a script, a layout or an animator: that file |
| Ctrl+Z, Ctrl+Y | Undo, redo |
| Ctrl+C, Ctrl+X, Ctrl+V, Ctrl+D | Copy, cut, paste, duplicate |
| Q, W (or V), E, R | Hand, move, rotate, scale |
| F, F2, Delete, Ctrl+A | Show the selection, rename, delete, select all |
| Ctrl+G, Ctrl+Shift+G | Group, ungroup |
| B, I | Paint tiles, take the tile under the mouse |
| X, Y, Z, Shift+Z | While painting: flip, flip upside down, turn right, turn left |
| Ctrl+B, Ctrl+Shift+B | Build, build and run |

**Ctrl+K: type what you want to do.** One field finds commands of all menus, components to add, objects of the scene, files and panels; a few letters are enough (`rb2` finds Rigidbody 2D) and one wrong letter does no harm. `>`, `@`, `#` and `?` in front look only among commands, objects, files and help. Beside a result stand its menu and its shortcut. While a game has the keyboard, Ctrl+K is the game's.

**What is this component for?** The question mark in its header, or F1, opens its help: what it does, each field, and how a script uses it. It works without the internet. Your own components are there too, with the `/// <summary>` above their class and fields; `[HelpUrl("https://...")]` on the class adds a button to a page of yours.

**In a 2D project** Transform shows X and Y, one rotation and the scale of both. The rest shows by itself when it is not zero (a scale: not one), and always with **Show 3D values** in Transform's menu.

**Properties, in short.** Drag a number's name to change it, or type it. A number field takes sums too: `1920/2`, `5*3+1`, `(7-1)*0.5`.
Escape gives up what was typed. In a text of several lines Enter makes a new line, and Ctrl+Enter or leaving the box applies it. Rest the mouse on a name to read what its author wrote about
it. An object, a component or a file is chosen from a list, or dragged onto its field. A component's dots hold Copy, Paste, Move,
Reset and Remove. A component whose script is gone keeps its values and offers the likeliest replacement.

## Working with several objects

- **Selecting (2D):** drag a frame from an empty spot in the Scene view. It catches every sprite it touches, except those larger than the frame in both directions (a sky behind the coins). Objects without a sprite are not caught; select those in Structure. Ctrl or Shift held at the press adds to the selection.
- **3D:** Ctrl+click and Shift+click add objects or take them out. There is no frame selection in 3D.
- **Moving:** drag any selected object, or its handles, and the others move, turn and scale along. The arrow keys nudge the selection by 0.1 in 2D, with Shift by 1, and by the snap step while snapping is on.
- **Snapping (2D):** the magnet in the toolbar snaps to the grid; Ctrl held during a drag does the opposite of the magnet. The steps are in the Scene bar (0.5 units, 15 degrees, 0.1 scale at first).
- **F** zooms the Scene view to the selection. Copy, Cut, Paste, Duplicate and Delete act on all selected objects, as one undo step.
- **Properties** shows the components that all selected objects have, with the values of the one selected last. A change goes to all of them; in Transform only the numbers that changed do, so setting X keeps every object's own Y. It is the same with every field of several numbers and with the settings of your own classes. A dash (—) stands where the objects have different values; typing over it gives all of them the same one. A changed list goes to the objects that had the same list, and the others keep theirs.

`Selection`, `GroupDrag` and `SceneEditing.InFrame` in `Editor.Services` hold the logic.

## The 2D scene

- **Right click** opens a menu for what is under the mouse; dragging with the right button still pans. On something not selected it selects that first; on the selection, or on a gap inside it, it is about the selection; on an empty place it offers Create here and Paste here. Where several things lie on each other, Select lists them all from the top, locked ones too.
- **Groups:** Ctrl+G puts the selection in a new group in its middle and asks for a name; nothing moves. Ctrl+Shift+G dissolves it. A click takes the whole group, a double-click goes one level in, Escape comes out one level. Parts can still be selected in Structure. A group can hold components, so "a door" is a group with a script. An ordinary parent is not a group: a click there takes the part, as before. A group that was stretched and turned gives its parts back as near as a turn and a scale can; the Console says so when something slants.
- **Rectangle tool (T):** drag a corner or an edge. A sprite changes its Size, with the box and circle colliders on the same object; an object that is only a collider changes the collider; a group, a tilemap or a parent changes its scale. Shift keeps the proportions, Alt keeps the middle in place. Several objects share one box. The Scene bar shows the size.
- **Snapping to objects:** a dragged object, corner or edge holds to the edges and middles of what is around it and of the main camera's frame, and pink lines show to what. The Scene bar switches it; Alt lets go while held. Shift moves along one axis. The grid has the word while it is on.
- **Order:** Ctrl+PageUp and Ctrl+PageDown pass the next thing that overlaps, with Shift to the very front or back. Only the selected objects' Sorting Order changes, within their layer, and a group's parts keep their order.
- **Align and Distribute** (menu, or the Scene bar) go by outlines. Align works from two objects, Distribute from three.
- **Collider shapes:** the button in the Scene bar, or "Edit collider shape" in the menu, puts the handles on the selected objects' Box, Circle, Capsule and Polygon Collider 2D ([points of a polygon](../engine/physics2d.md#in-the-scene-view)). A tilemap's collider comes from its tiles.
- **Lights:** a selected Light 2D has handles for its radius, core and the sides of a spot's cone. A Shadow Caster 2D shows its outline; with the shape Own its corners can be dragged, a small square between two makes a new corner, Alt and a click takes one away. The sun in the Scene bar shows the scene without its lights.
- **Cameras:** the selected camera shows what it sees in the corner of the view; the Scene bar switches that off.
- **More keys:** V is Move too, F2 renames, Ctrl+A selects everything that shows and is not locked.

`ObjectGroups`, `DrawOrder`, `Arrange`, `NeighbourSnap`, `RectTool`, `BoxResize`, `ColliderShapes` and `LightShapes` in `Editor.Services` hold the logic; `RectTool`, `NeighbourSnap` and `Arrange` know only rectangles, so another view can use them.

## Tiles, sprite sheets, prefabs and lists

- **Tiles:** select a Tilemap and choose a tile in Properties, or drag over several: they are painted as one stamp. Brush, Line, Rectangle and Fill paint, Ctrl erases with each of them. Select takes a piece of the map to move, copy, turn or delete. X, Y and Z flip and turn, I takes the tile under the mouse, Alt + drag a piece. B turns painting on and off. Auto tiles have buttons above the sheet and fit their edges ([tilemaps](../engine/tilemaps.md#editing)). Files of Aseprite, Tiled and LDtk in Assets are imported whenever they change ([importing art](../engine/importing-art.md)).
- **Sprite sheets:** a Sprite Renderer shows its texture cut into cells. Set the cell size, margin and spacing and click a cell to show only it. A texture cut in the [Sprite Cutter](#sprite-cutter) shows its cuts there instead. Ctrl+click cells in order and press "Make an animation": it is saved in `Assets/Animations` and put on the object.
- **Prefabs:** "Make a prefab" in an object's menu saves it in `Assets/Prefabs`. Its copies have blue names and a bar in Properties: what is different on this copy, Open, Apply to all, Revert, Unlink. Double-click a prefab to edit it by itself; Ctrl+S updates every copy. A variant follows another prefab except where you changed it. See [prefabs](../engine/assets.md#prefabs).
- **Lists:** arrays and lists of numbers, texts, colors, assets, objects and the like are edited in Properties, and so are lists of your own classes: the plus adds an entry, the cross removes one, and dragging the dots before an entry moves it to where the line shows.

## Scene files and unsaved changes

- **Saving:** Ctrl+S saves; a scene that was never saved prompts for a path relative to Assets. Writes go to `*.tmp` and are then swapped in, so a crash cannot truncate the scene.
- **Unsaved changes:** New, Open and Exit (including closing the window) ask Save / Don't Save / Cancel while the scene has unsaved changes.
- **Deleting** in the Project panel moves files to the system's trash, with their `.meta`: brought back to the same place, they are the same assets for every scene.
- **Another engine version:** the project says in `Settings/EngineVersion.txt` which engine last opened it; keep that file in version control. Another engine first
  copies scenes, scripts and settings (files up to 512 KB) to `Library/Recovery/Engine-<old version>`. One that is surely older changes nothing and
  warns in the Console; so the copy is also made for an engine you built yourself, whose builds count from 1, and when the file cannot be read (a git conflict in it).
- **After a crash:** everything unsaved (the scene, layouts, animators, scripts) is also kept every minute in `Library/Recovery`. The next start
  offers it: **Put it back** writes it into the files and keeps what was there in `Library/Recovery/Before`; **Leave it** goes on with the files
  as they are.
- **Changes from outside** (git, another program): a scene, layout or animator without unsaved changes is read again by itself. With unsaved changes
  yours stay in the editor, the Console says so, and saving first puts the other version in `Library/Recovery/Outside`, so neither is lost.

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
- **Play Mode:** undo is off while playing, because Play Mode edits are discarded on Stop anyway. What you [keep](#keeping-changes) is one step after Stop.

## Structure

- **Order and parents.** Drag a row, or several selected ones. On the middle of a row they go inside it, last. Between two rows a line shows where they land, as far in as the objects around it. Under the last child of something, move the pointer left to come out of it. Below all rows is the end of the scene.
- **While dragging**, the tree scrolls near its edges, a closed row opens when the pointer rests on it, and Escape puts everything back. Objects stay where they are in the world. One drag is one undo step.
- **Order matters** for UI: later is drawn on top.
- **Selecting in the scene** opens what the object is in and scrolls to its row.
- **Long names** end in "…", and the whole name shows on hover. The eye, the lock and the pin take room only under the mouse or while they are on.
- **Keys:** up and down select, right and left open and close, F2 renames, Delete deletes.

## Console

- **Double-click** a message (or press Enter) to open the file and line it is about: your script in a call stack, a compiler's error, or the line that logged it. Right-click > **Open** lists the whole stack. The preferences say whether it opens here or in your own editor.
- **Collapse** keeps a message that repeats on one line, with a count.
- **Clear on Play** and **Pause on error** are switches in its bar. Both are off at first, and remembered. Without Pause on error the game goes on when a script fails.
- **Finding:** Info, Warnings and Errors show or hide a level, and the field finds text in the message, the error, the class or the namespace.
- The last 10 000 messages are kept.

## The editor comes back as you left it

For each project the editor remembers the open scene, the files open in the tabs and the tab in front, the size and place of its window, the
sizes of the panels and which are folded, the tools you gave a tab, where you looked at each scene from and the Game view's screen. This is in `Library/Editor/workspace.json`, which is only yours; delete it to
start afresh. A file that is gone is left out, a scene that is gone gives way to the project's first one, and on a screen that is
not connected the window opens in the middle of the main one. The first time, on a screen too small for its usual size, the window fills the screen.

## Runtime diagnostics in Play Mode

The game's debug interface runs inside the Game view during Play Mode, with its own ImGui context: the HUD (F1), profiler (F2), console (F3), debug drawing (F4), warnings (F5) and all windows (F6). The Game view must have focus for these keys. Its draw counts are the game's own; the Scene view and the editor UI are not included. The editor's Profiler panel and the game's diagnostics share one profiler.

**Window → Diagnostics Settings** edits the project's `diagnostics` section: debug UI toggles, keys, the HUD's look, budgets and thresholds, and which windows and metric providers exist. Changes apply from the next Play. **Save to project** writes them into the `.brlsproj`, so exported Debug builds use them too. See [Runtime diagnostics](../engine/diagnostics.md).

## Script Editor

The Script Editor is docked next to the Scene and Game views.

- **Opening files:** double-click a script or text asset in the Project panel, or press **Edit in Script Editor** in a script's inspector. Assets that open here include `.brlss`, `.json`, shaders, `.brlsanim` and `.brlsmat` (`.brlsanimator` opens in the Animator). The **C# scripts** list opens files from `Scripts/`, and **New** makes a C# component or a mission from a template and asks for its name.
- **Content bundles:** right-click a prefab in the Project panel, **Build content bundle...**: give the bundle a name, the kind the game expects (for example `borealise.world`) and the folders whose assets the game already ships (an SDK's). It is packaged in the background with what the prefab references and written to `Builds/bundles/`; the log reports the file or the problems. See [content bundles](../architecture/content-bundles.md).
- **The Project panel's Scripts root:** below Assets, the folder tree has **Scripts**, the C# scripts project (the folder of `scripts.project`, or `Scripts/`), with its subfolders; build output (`bin`, `obj`, `.vs`, `.vscode`) is hidden. Double-click a file to open it. Right-click a script there, or a script or text asset under Assets: **Open in Script Editor**, **Open in External Editor**, **Show in Explorer**.
- **Colours:** C# and `.brlss` are highlighted in VS Code's Dark+ colours, in a monospaced font (Consolas on Windows, DejaVu Sans Mono or the like on Linux: `SystemFonts`) with line numbers: keywords, control flow, types, function calls, variables, strings (C# verbatim, interpolated and raw strings across lines), numbers, comments and preprocessor lines. Shaders and JSON use the C# colours; other text files have none. The highlighting is lexical (no semantic analysis), so a call to a type's constructor or an attribute shows as a function.
- **Completion in C#:** a list of what can be written opens after a dot, with the first letter of a word, after `override ` (the component's events, written whole)
  and with Ctrl+Space; Enter or Tab takes the marked entry. It knows the engine, .NET and the project's other scripts as saved. The compiler behind it is the one of the
  installed .NET SDK (`SdkCompiler`), which scripts need anyway, so the editor does not ship it; without an SDK there is no list.
- **Finding:** Ctrl+F finds, Ctrl+H replaces. Every match is marked in the text; Enter or F3 goes to the next one, with Shift to the one before.
  The buttons are for the same letter case (Alt+C) and whole words (Alt+W). In the lower box Enter replaces one match and Ctrl+Enter all of them,
  which is one undo step. Escape closes the bar.
- **Going places:** Ctrl+G goes to a line. F12, or Ctrl+click, goes to where the name is declared, in this script or another of the project, and
  Alt+Left comes back. What belongs to the engine or .NET has no script to open; the line under the text says where it is from.

- **Saving:** Ctrl+S saves the file while the Script Editor has focus (and saves the scene otherwise). Tabs mark unsaved files.
- **Changes from outside:** a clean tab reloads when the file changes on disk; a tab with unsaved edits keeps them and shows a warning.
- **Checking:**
  - `.brlss` is compiled as you type; click a diagnostic to jump to its line.
  - `.cs` errors are underlined shortly after you stop typing, and listed under the text; rest the mouse on one to read it. Only this
    script is checked, against the project's other scripts, in the background (`CodeAnalysis`). An error the build did not have for the same
    code, such as a name made by a source generator, is not shown.
  - Saving a `.cs` file triggers the usual recompile and hot reload. The build's errors and warnings are listed under that file.
- **New files:** **+ C# component** creates `Scripts/<Name>.cs` with a component skeleton, and **+ Mission** creates `Assets/Missions/<Name>.brlss`.
- **Open externally** opens the file in the external editor at the caret's line (see below).
- **Closing** a tab with unsaved edits asks about them first, and so do Play, a build and closing the editor.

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

The UI Editor makes the screens of a game: menus, counters, a pause. It edits UI layouts (`.brlsui`, see [game UI](../ui/ui-system.md)). It is docked next to the Scene and Game views.

- **Opening layouts:**
  - Double-click a `.brlsui` asset in the Project panel, or press **Edit in UI Editor** in its inspector.
  - **Create > UI Layout** (right-click empty space in the Project panel's file list) makes a full-screen layout in the current folder and opens it.
  - `--edit Assets/UI/Menu.brlsui` opens one on start.
- **Palette** (top left). Drag a thing onto the preview, or click it to put it into the selected element; the yellow frame shows what will hold it. **Ready screens** (main menu, pause, game over, counter and bar) fill the whole layout. What their buttons do and their numbers show is chosen in the inspector, under **Shows** and **When pressed**; their action names (`play`, `resume`, `restart`, `menu`, `quit`) and data names (`points`, `health`) are there for scripts too. They are ordinary widgets: take them apart as you like.
- **Element tree** (bottom left). Click to select, with Ctrl or Shift several, drag a row onto another to put it inside, or between two to change the order; the right button opens the same menu as in the preview. **Add** puts the widget chosen in the list into the selected element, or next to it when it cannot hold others; **Duplicate**, **Delete**, **Up** and **Down** act on what is selected. The root cannot be deleted.
- **Preview** (center). It is drawn with the game's UI renderer at the chosen resolution, with real fonts and images. Everything can be laid out here with the mouse:
  - **Click** selects what is seen there, also where it reaches out of its parent; **Shift+click** adds to the selection or takes away from it.
  - **Drag** moves what is selected. It catches on the edges and middles of its parent and neighbours, with a line to show it; hold **Alt** to move freely.
  - The **handles** resize. In a row, a column or a grid only the right and bottom ones are there. **Shift** keeps the shape; an element with proportions always does.
  - The **wheel** over a list scrolls it when it or something in it is selected, to reach what is further down. That is not saved.
  - A drag also **changes what holds an element**: over another panel, a row, a column, a grid or a list a yellow frame shows where it goes, and in what lines its children up a thick line shows between which two. It goes there when you let go; dragged out, it stays where you let it go. Several selected ones go together, in their order. With **Ctrl** it stays in what holds it and only moves. What you drag from the palette lands at the line too.
  - **Ctrl+G** puts what is selected into a new panel that lines it up as it lies there: a column, a row or a grid, with the gap and the alignment it had. The right button has **Group** to choose which, or a panel in which everything stays. What held both edges of the screen still does. **Ctrl+Shift+G** takes a panel apart and leaves everything in its place.
  - In a row, a column or a grid **Place freely** in the inspector lets go of everything in that parent, where it is.
  - The **right button** opens a menu: **Add here**, Cut, Copy, Paste, Paste inside, Duplicate, Delete, and **Order** (to the front, forward, backward, to the back). In a row, a column or a grid the order changes the **ZIndex**, since the place there is where it stands.
  - **Arrows** move by a pixel, with Shift by ten. **Ctrl+C**, **Ctrl+X** and **Ctrl+V** copy, cut and paste, also into another layout, with everything inside; **Ctrl+Shift+V** pastes into the selected element. **Ctrl+D** duplicates, **Ctrl+A** selects everything beside the selected element, **Delete** removes, **Esc** gives up a drag or selects the parent.
  - **Nearer:** **Ctrl** and the wheel go nearer where the mouse is; the middle button, or **Space** and a drag, moves the picture, and so does the wheel. **0** shows all of it, **1** its real size, **F** what is selected. Above 800% lines show the single pixels.
  - **A picture dragged from the Project panel** becomes an Image where you let go. On an Image, or on an element with a picture behind it, it takes that one's place.
  - **Other texts** (the list in the toolbar): 40% longer ones, Polish letters, or one of the languages of `Texts.csv`, to see whether they fit, on the other screens too. The layout stays as it is.
  - **Other screens** under it show the same layout on a phone (on its side and upright) and a tablet. What does not fit on one is framed in red and counted; a click edits the layout on that screen. A thing dropped near a corner or a side is tied to it, so it stays there on all of them. The sizes are those a game's window has: on a phone density-independent pixels.
  - **Warnings.** The number in the toolbar says how many things a player would trip over, on the edited screen and on the other ones; a click lists them. They are: what reaches out of the screen or is cut off by its parent or a list, texts that do not fit or are under 10 points, buttons under something that takes the clicks, sizes that disagree, and on touch screens what is smaller than 44 points or closer than 8 to the next one. A click on a line selects the element on a screen where it happens. **Fix** ties it to the nearest edge, or sets **Finger Size** for the whole screen; **Ignore** keeps quiet about an element that is meant to be so (**Without Warnings** in its properties). They are never errors, and with **Other screens** off there are none.
- **Theme** (in the toolbar) shows the colors, corners and font of all the game's screens in place of the inspector: see [themes](../ui/ui-system.md#themes-of-a-game).
- **Inspector** (right). The scene's Properties panel makes room for it while a layout is open.
  - **Place**: nine places of the parent and three ways to fill it (full width, full height, all of it). A click sends the element there; with **Shift** it stays where it is and only follows that place on other screen sizes. The yellow cross in the preview is the place it follows. A fill **holds the edges**: yellow bars show which. A second click on a fill leaves a gap of 16 pixels, and a drag of a handle changes one gap. What was made with 100% has the button **Hold the edges instead of %**.
  - **Width** and **Height**: Pixels, Percent (of the parent), Fits Content, Between Edges, and in a row or a column Rest Of Space and Equal Parts. In the number `50%` makes pixels a percentage, and `240` the other way round. **Can Shrink** lets an element give way when a row is too short.
  - **Proportions**: 1:1, 16:9, 4:3, its own or, on an Image, those of the picture. With one side given, the other follows.
  - **What is in it**: how a panel or a list lines up its children; only what does something there is shown. A new **Grid** has as many columns as fit.
  - **When the text is too long**: the next line, up to some lines, smaller letters, sliding, or an ellipsis. A new button goes on in the next line and gets higher.
  - With the root selected and several screens in the scene, **Order of the screens** says which is drawn over which: drag the rows.
  - **Shows** and **When pressed**: what the element shows and what a button does, chosen from lists, without a script. The first time, **Put it into the scene** adds the layout to the open scene. See [a UI without code](../ui/ui-system.md#a-ui-without-code).
  - name, text, placeholder, and font (an asset path such as `Fonts/Title.ttf`, or `asset:<guid>`);
  - every stored property of the widget, including the **Action** name that game code binds;
  - style values: an empty color shows the one of the theme, and the picker offers the theme's colors; the x beside a color takes it away. Then per-state styles (hover, pressed, focused, disabled, checked).
  - **Data bindings**: one `property = name` per line (`text = score`), applied when the box loses focus. Game code sets the names with `UIDocument.Data` ([data in layouts](../ui/components.md#data-in-layout-documents)).
  - Units take `120`, `50%` or `auto`, numbers and units take sums (`1920/2`, `100/3%`), and pictures and fonts are chosen from a list or dragged from the Project panel; press Enter to apply. An empty **Max Width** or **Max Height** means no limit.
  - **Several elements:** what all of them have is shown, and a change goes to all of them as one step. A dash (—) stands where they differ. Name,
    data bindings, **Shows** and **When pressed** are for one element at a time.
- **Copies** get names of their own (`Play`, `Play2`), since scripts find elements by name. What a copied button does stays shared with the first one until
  it is changed.
- **Saving and undo:** Ctrl+S saves and Ctrl+Z / Ctrl+Y undo and redo while the window has focus. A drag or a typed value becomes one step. **Save*** marks unsaved changes.
  - What a button does and what an element shows is partly in the layout and partly in the scene. It is one step for both: Ctrl+Z here or in the
    scene takes back both, and saving the layout saves the scene too when it has new links.
  - With **Theme** open, Ctrl+Z and Ctrl+Y go through the changes of the themes, which are written by themselves.
- **A missing font** does not stop a layout from opening, here or in the game: the default font shows, the inspector says `(missing)`, and the
  reference stays in the file until another font is chosen.
- **Closing** the layout or the editor, Play and a build ask about unsaved changes first.

## Files

The Project panel shows the files of a folder as tiles with small pictures: a picture itself, the first frame of an animation, the first
sprite of a prefab, the sheet of a tile set. The slider makes them larger or smaller, down to a plain list; the size is remembered.

- **Finding:** the search looks through the whole project, for every word you type, in any order. The list beside it leaves one kind: pictures, sounds, prefabs, scripts... Double-click a folder that was found to go into it. Escape ends the search, Ctrl+F starts it.
- **Cut pictures:** the arrow on a picture that was cut into sprites shows its cuts after it. Drag one to the scene, to a field or into the UI Editor like a file; several dropped on the scene stand next to each other. Right-click several for an animation of them: they must have one size and stand in a grid. The search finds cuts by their names.
- **Selecting several:** Ctrl + click adds one, Shift + click takes all up to it, Ctrl+A takes everything shown. The arrows, Page Up and Down, Home and End work too.
- **Copies:** Ctrl+D puts a copy beside each file or folder ("coin 1.png"). It has the same import settings and is an asset of its own. What refers to the first one still does; a copied animation or prefab still uses the pictures the first one uses. Scripts are left out, since two classes of one name do not compile.
- **Moving:** drag what is selected onto a folder, in the tree or among the tiles. What refers to the files follows, also the start scene and the icon in the project file. A file whose name is taken there stays where it was, and a line above the tiles says so.
- **From the desktop:** drop files and folders onto the panel or one of its folders, or choose **Import Files...** in the menu. They are copied; yours stay where they are. When a name is taken the editor asks: **Keep both**, **Replace** (the old file goes to the trash, and whatever used it shows the new one) or **Skip these**. Dropping under **Scripts** copies into the C# project.
- **Asset fields:** in Properties and in the tools, click a field to choose from a list with pictures and a search, or drag a file onto it. A field that needs another kind of file turns red and says what it needs. None or the Delete key empties it. The button at its end shows the file in the Project panel, and the selection stays.

## Project Settings

**Edit > Project Settings** holds what belongs to the game and is shared with the team through the project file (`.brlsproj`): the name,
version, icon and start scene, the window, the splash and loading screens, the build profiles, and a few advanced values. Nothing is
written before **Save** (Ctrl+S). **Revert** goes back to the file.

**Drawing layers** lists the [layers](../engine/game-2d.md#what-is-drawn-over-what) sprites, tilemaps and particles are on, from the farthest to the nearest: drag them by their grips. Taking away a layer that is used says in which scenes first.

- A wrong value is told at the bottom, and cannot be saved.
- When something else changed the file meanwhile (Git, a text editor) it is not written over. **Read again** takes the new file and puts your changes on top.
- What the window does not show stays in the file as it is. A value that is the usual one is not written at all.
- The version is one to three numbers, such as `1.2.0`. Android shows and compares it; scripts read `Application.GameVersion`.
- Play, a build and closing the editor ask about changes that are not saved.

## Preferences

**Edit > Preferences** holds what belongs to you and not to a project. It is saved in `editor-preferences.json` (see above). A change works at
once, and **Back to defaults** puts back one page.

| Page | What it sets |
|---|---|
| General | Pictures a second in front and in the background, undo steps, how often unsaved work is copied |
| Scene view | Zoom speed and wheel direction, fly speed, grid steps, snapping, gizmos and grid. The bar over the scene sets the same; the editor remembers it |
| Play Mode | Clear the Console at the start, pause on an error, pause while another program is in front |
| Scripts | Compile C# as soon as a file is saved or only at Play, and the [external script editor](#external-script-editor) |
| Script Editor | Letter size, tabs, line numbers, long lines, the cursor's line |
| Tool windows | A tab or [its own window](#a-tool-in-its-own-window) for each tool |

While another program is in front and no game plays, the editor draws 15 pictures a second, to save power. Set **In the background**
to **As in front** to turn that off.

## A tool in its own window

Script Editor, Animator, Conversations, UI Editor, Tile Set, Sprite Cutter, Sprite Animation and Input are tabs beside the scene, or windows, for a second screen for example.
A tool without an open file waits under the **+**; the x on its tab puts it back there, and asks about unsaved files first.
Right-click the tab and choose **Open in its own window**; the button in the window's corner makes it a tab again. **Edit >
Preferences** has the same choice for each of them. The editor remembers it, with the window's place and size. Closing such a window
only hides it: its tab, or a double-click on a file, brings it back with what was open. Scene and Game stay in the main window.

## Sprite Cutter

Cuts one picture into many sprites. Double-click a picture in the Project panel, or select it and press **Cut into sprites**. The cuts belong to the picture ([how they are kept](../engine/assets.md#pictures-cut-out-of-a-texture)).

- **By a grid.** Set the size of a cell, or how many columns and rows there are, the margin and the spacing. Dashed lines show what **Cut** would do. Empty cells are left out.
- **By shapes.** Finds the pieces that do not touch. **Join within** makes one of pieces only so many pixels apart, **Smallest shape** leaves crumbs out.
- **By hand.** Drag on an empty place to draw a cut. Alt+click a shape to cut it out exactly.
- **Changing cuts.** Drag a cut to move it, its corners and sides to resize it, the circle for its pivot, the green lines for its border. The arrows move the chosen ones by a pixel, with Shift by 8. Ctrl and Shift choose several, Ctrl+A all; what you type then goes to all of them, and a name gets a number at its end.
- **Cutting again** keeps the names of cuts that stay where they were, and what uses them. Before used cuts go, the editor says where they are used.
- **A picture of another size** than when it was cut: a line above it offers to scale the cuts with it. Cuts outside the picture are red.

The wheel zooms, the middle button or Space moves the picture, F goes to the chosen cuts. Ctrl+S saves, Ctrl+Z and Ctrl+Y undo and redo.

## Sprite Animation editor

Makes a [sprite animation](../engine/animation.md) (`.brlsanim`). Double-click one, right-click a folder in the Project panel and choose
**Create > Sprite Animation**, select a texture and press **Make a sprite animation**, or press the button under a `SpriteAnimator`.

- **Pictures.** Click the sheet: each click adds a frame after the chosen one, a drag adds several. The numbers on the sheet say where a picture is used.
- **Order.** Drag frames in the strip under the sheet. Shift and Ctrl choose several, Ctrl+A all, Ctrl+D doubles them, Delete takes them out.
- **Time.** **Frames / s** is for the whole clip; **Seconds** gives the chosen frames their own time, 0 takes it away.
- **At the end:** loop, once, ping-pong, or ping-pong once.
- **Preview.** Space plays and stops, the arrows go from frame to frame, and the list next to them sets the speed. The layers button shows the frame before through this one.
- **Pivot.** Drag the cross in the preview, for the chosen frames. **Pivot for all frames** takes it for the whole clip.
- **Events.** A name, and a value if you like, that [scripts hear](../engine/game-2d.md#frames-that-do-something) when the frame shows.
- **Clips of the rows** makes a clip of each row of the sheet at once: name them, clear the names you do not want. Empty cells are left out. Tags of an Aseprite file [become clips by themselves](../engine/importing-art.md).

Ctrl+S saves, Ctrl+Z and Ctrl+Y undo and redo, one step for each thing done.

## Tile Set editor

Opens tile sets (`.brlstiles`, see [tilemaps](../engine/tilemaps.md#tile-sets-brlstiles)): double-click one, or press **Edit** in a map's palette. The sheet is on the left (Ctrl + wheel zooms), its texture and grid on the right. A new texture brings a guess of the grid. Below are four pages:

- **Shapes:** choose tiles on the sheet (drag, Ctrl + click, Ctrl+A) and click what is solid of them. For a shape of your own drag the corners of the large picture; a double-click on a side adds a corner, a right click takes one out.
- **Tags:** tick the words the chosen tiles have, or add a new one. The last one used is marked on the sheet.
- **Auto tiles:** add one and click its block on the sheet; the inside corners and other middles are clicked the same way.
- **Animations:** add one by dragging over its frames, set the speed, and it plays beside the list.

Ctrl+S saves, Ctrl+Z and Ctrl+Y undo and redo here. The open scene shows a change once it is saved.

## Input

The project's [input actions](../engine/input.md#the-projects-actions): what the game calls "jump", and the keys, mouse and gamepad buttons and touches that do it.

- **Actions** are on the left. **+** adds one, Del deletes the chosen one. An empty list offers move, jump, interact and pause for a start.
- **A control:** click it, then press the key, or the mouse button on it, or the gamepad's button or stick. Escape leaves it as it was. The arrow beside it has the list of everything, touches too.
- **Several controls** for one action are added below. A direction takes four keys, or a stick, or the mouse's movement; an axis takes two keys.
- **Sensitivity and dead zone** are shown for sticks, triggers and movements.
- **A yellow sign** marks an action without controls, or one whose key another action has as well.
- **Changed in the game:** what a player of the game rebound is remembered there and goes before what is set here. The tool says so while the game plays, and **Reset in the game** ends it.
- **In Play Mode** a lit dot shows what is pressed, with its value, and a change here counts in the game at once. Put the tool in its own window to see it beside the game.

Ctrl+S saves, Ctrl+Z and Ctrl+Y undo and redo here.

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
  - States are nodes: the default state has an orange border. During Play Mode, a state a running `ModelAnimatorController` or `SpriteAnimatorController` of this asset is in is green, with a bar showing how far it has played.
  - **Any State** is the teal node.
  - Drag nodes to move them. Middle-drag or Alt+drag pans, and **Frame** brings the nodes back into view.
  - Right-click the graph for **Add State**, or **Add State for Clip**, which is named after the clip. Right-click a state for **Make Transition** (then click the target state), **Set as Default State** and **Delete**.
  - Click an arrow to select its transition; Delete removes it.
- **Inspector** (right): a state's name (transitions follow renames), clip, speed and looping. A transition's fade, exit time and conditions; each condition offers the comparisons its parameter's type allows.
- **Where the clips are:** the list in the toolbar has **Sprite animations**, all those of the project, and the models. With sprites the states play `.brlsanim` files, see [states for sprites](../engine/animation.md#states), and there is no fade. Without a choice, clip names are typed.
- Under a `SpriteAnimatorController` in Properties is a button that opens its controller, or makes one.
- The toolbar shows whether the controller is valid; hover the problem count for the runtime's messages. **Ctrl+S** saves, **Ctrl+Z/Y** undo and redo while the window has focus.
- Node positions are saved under `"editor"` in the file; the runtime ignores them.

## Terrain

Terrain worlds are edited as in Unity: select the terrain and its tools appear in Properties, under the `WorldTerrain` component. The Scene view then places and paints with TerrainHeaven's tools. See [terrain](../engine/terrain.md) for the world itself.

**Start editing:**

- Click anywhere on a terrain's surface in the Scene view: this selects the whole terrain GameObject.
- Or select it in Structure.
- Or double-click a `.brlsterrain` asset in the Project panel: this selects the WorldTerrain of the open scene that uses it.
- Or start the editor with `--edit <file.brlsterrain>`.
- A WorldTerrain without a world gets one from **Create world asset**: `Assets/Terrain/<name>.brlsterrain`, holding a 60 × 60 tile.

**Stop editing.** Select anything else: click another object, or click empty space with the Select tool. Clicks the terrain does not use (no node or surface under the Select tool, no ground under a placing tool) select what is under the mouse, as usual. Editing also stops when Play starts or the scene changes.

**Saving.** Every finished action is saved to the `.brlsterrain` file at once and recorded in the world's own history. **Ctrl+Z/Y** undo and redo it while editing; scene undo resumes when editing stops.

**Tools.** Left drag uses the chosen tool. Alt, middle and right drag still move the camera.

| Tool | What it does |
|---|---|
| Select | Click a node or surface to select it. Drag a node to move it on its height; Shift + drag moves it vertically. Ctrl + drag moves a whole element. |
| Road, River, Cut spline, Fence, Stairs | Drag from start to end on the ground plane. Ctrl curves the element, with handles at the thirds. Shift snaps the end to 45° steps. An end dropped on a free node of another element connects to it, as a road onto an intersection outlet. |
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

Selecting a `.brlsmat` in the Project panel shows it in Properties ([format](../graphics/materials-and-lighting.md)):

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

- **Project Hub.** Starting the editor without a project, or **File → Project Hub**, opens the hub: recent projects (right-click to remove one), New Project (choose 2D or 3D, then a template of that profile), and Open. The editor works with the project's profile only: it registers that profile's components, draws with its passes, and creates its tools (terrain tools in 3D projects), so the other profile's assemblies are never loaded. The log line "Engine assemblies loaded for this ... project" at exit lists what a session loaded. Opening a project from before profiles saves its inferred profile (keeping `<name>.brlsproj.v1.bak`); when its scenes mix 2D and 3D, the hub asks which it is. The recent list is kept in `%APPDATA%/Borealise.Engine/recent-projects.json`.
- **Build menu (`BuildController`).** Build Settings (profile, output folder, the Android app id and how the phone is held), Build (Ctrl+B), Build and Run (Ctrl+Shift+B), Stop the Build, Run Last Build, Validate Project, Open Build Folder.
  - Work runs on a background task while the editor stays usable. The toolbar shows the stage it is at, such as "Building: Assets (N s)"; Build Settings lists the
    stages with the time each took. Problems go to the Console, with what to do about them where there is something to say.
  - **Stop** ends a build at once. The game built before stays as it is: the new one takes its place only at the very end. Closing the editor during a build asks first.
  - After a build, Build Settings shows its size, the difference from the one before and what takes the space (from the build report).
  - **Quick build** is for trying the game, not for giving it away: packed less and without the code made ready for the machine, so it is built sooner and starts slower. It goes into `Builds/quick`.
  - **Build and Run** opens a browser build in the browser, from a small server on this computer. A game for another system is not started; the Console says where it is.
  - When a game started from the editor still runs and keeps its files, Build Settings offers to close it and build again.
  - Builds use the files on disk, so unsaved scene changes are offered for saving first.
- **Publish for the Browser (`WebPublisher`, `WebPublishDialog`).** Build menu and Build Settings: makes `Builds/<name>-web.zip` of the game, a ZIP that
  itch.io takes as it is (`WebZip`: `index.html` at the top, its limits checked), without a terminal.
  - Open scripts and the scene are asked about first.
  - .NET's WebAssembly tools are installed after asking (`WebTools`). When .NET belongs to the system the window gives the command
    to run instead, and on Linux it names a missing libatomic or Python before the download.
  - "Try It" serves `Builds/web` on this computer only (`LocalSite`), for as long as the editor runs.
- **Run on a Phone (`AndroidRunner`, `PhoneDialog`).** Build menu: chooses a connected phone (cable or Wi-Fi), builds an app to try the game with, sends what
  changed, starts it and passes its log to the Console; Stop ends it there. See [trying a game on a phone](../build-system/android-export.md#trying-a-game-on-a-phone).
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
2. **While playing**, the copy runs on its own `GameClock` and `FixedTimestep`, which start at zero. Keys, mouse and a gamepad reach it; the gamepad is read through GLFW beside the shell's window (`HostedWindow.ReadsGamepad`). `SceneManager.LoadScene` replaces only the copy. Edits made in the panels change the copy; the orange frame, the toolbar and Properties say so. An error in a script is logged, and the game goes on.
3. **Stop** unloads the copy, running `OnDisable` and `OnDestroy`. The edit scene was never started, so nothing needs restoring and the unsaved-changes flag is unchanged, unless you kept something.

| Keys | |
|---|---|
| Ctrl+P | Play, Stop |
| Ctrl+Shift+P | Pause, go on |
| Ctrl+Alt+P | One frame forward; pauses a running game |

They work while the game has the keyboard too.

### Keeping changes

While the game plays, each component in Properties has a **Keep** button. At Stop the kept components go into the edited scene as they were, in one undo step; everything else goes back.

- A component is kept as it is when you press Keep. What you change on it afterwards is kept as well; what the game does to it is not.
- **An object made while playing** is kept whole, with what is under it, under the same parent. When that parent is not kept, it goes to the top of the scene, in the same place.
- **An object the game destroys** after Keep still gets its changes.
- **A reference** to something made while playing and not kept goes back to what it was before Play. The Console names it.
- In another scene the game went on to, Keep is off: that scene is not the one being edited.
- Closing the editor stops the game first, and asks about the kept changes like any others. When the editor crashes while playing, they are lost.

### The game's screen

The button at the left of the bar over the game chooses what it is shown on:

- **Free size** fills the view.
- **A ratio** (16:9, 21:9, 9:16...) is as large as fits.
- **A resolution** draws exactly those pixels and makes them fit. **Own size** has two fields for yours.
- **A phone or a tablet**, upright or on its side, has the size a game's window has there in points, so the UI is as large as on the device. The picture is as sharp as the view allows.
- The **phones with a camera in it** draw the camera and the strip for gestures over the game and tell it their safe area ([UI](../ui/ui-system.md#phones-with-a-camera-in-the-screen)).

The arrow turns the screen. The speaker mutes the game in the editor only.

## Limitations

- **Undo/redo covers the edit scene only.** Asset changes (import settings, renames, deleted files) are not undone.
- **Scene and Game views are sized in window coordinates.** On high-DPI displays they render at logical resolution, so they are slightly soft.
- **Opening and saving a scene** uses the editor's own list of the project's Assets, not the system's file window.
