# Game UI, text and window

The code builder, reactive control flow, motion, design system and higher-level components are in
[components.md](components.md).

This document starts with the Phase 0 audit and plan, then describes the system as it is built.

## Audit (Phase 0, 2026-11-04)

| Area | What exists | Consequence |
|---|---|---|
| Rendering | `IGraphicsDevice` (Vulkan 1.4 backend), `SpriteBatch`/`Renderer2D` with the sprite shader, `DrawCommand` with scissor, streaming vertex buffers | UI geometry uses the sprite vertex format and shader: no new shader, one material |
| Textures | Created once, with no update API | Added `IGraphicsDevice.UpdateTexture`: a staging copy in the frame's upload commands, so a glyph atlas grows without a GPU wait |
| Text | None in the engine; only ImGui's font in the debug UI. `.ttf`/`.otf` were recognized as `Font` assets but never loaded | New text stack in `Borealise.Engine.Graphics/Text` |
| Input | `InputState`: keys, mouse, wheel, OS text input (`KeyChar`, layout- and IME-aware), a capture used by the debug overlay | Added a game-UI capture layer below the overlay (`CaptureForUI`, `ForUI`) |
| Window | `GameWindow`: title, size, VSync, resizable, hidden; project `window` settings (title, width, height, vsync, resizable) | Needs icon, fullscreen and borderless, min/max size, position, top-most, and a runtime API |
| Scenes | Per-scene systems through `scene.Systems` (for example `AudioSystem.Attach/For`), and a thread-static current scene for facades | `UISystem` follows the same pattern; `UI.CreateContext()` uses the current scene |
| Assets | GUID asset references, asset types (`Font` included), content archives | Fonts and images are referenced by GUID; UI layouts become a new asset type |
| Diagnostics | Metric providers, debug overlay windows | UI statistics go into a provider and a window |

### Dependencies (verified 2026-11-04)

| Package | Version | Use | Notes |
|---|---|---|---|
| StbTrueTypeSharp | 1.26.13 (2026-08) | TrueType and CFF (OTF) parsing and rasterization | Pure C#, MIT, same author as StbImageSharp (already used), no native code |
| HarfBuzz | not added | Complex-script shaping and ligatures | Not needed for Latin, Polish, Greek or Cyrillic; would add a native library. Possible later extension |
| FreeType | not added | | Native; stb's anti-aliased rasterization is sufficient for UI sizes |

stb_truetype skips GPOS kerning inside extension lookups (type 9), which current fonts use (Source Sans 3 does). The engine reads those itself (`GposKerning`).

### Decisions

- **Bitmap glyphs, not SDF/MSDF.** Glyphs are rasterized at the exact pixel size they are drawn at (UI scale and DPI included), so text is sharp, and the sprite shader is reused. SDF would only pay off for heavy zooming of world-space text; it can be added behind the atlas later.
- **One atlas texture for text and UI shapes.** Glyphs, a white block and generated corner pieces share 1024x1024 pages, so a whole UI is usually one draw call.
- **Clipping on the CPU.** Rectangles are clipped by trimming quads and their UVs, so scroll views do not split batches.
- **Rounded clips.** An element with `Overflow.Clip` (`.Clip()`) and a corner radius cuts its children to its rounded
  shape: quads reaching into a corner are cut in rows one pixel high, the partly covered pixel at either end drawn at
  its coverage, so the curve is smooth and the batch stays one draw. Layout carries the nearest such ancestor
  (`PaintRound`); a clip inside it keeps it.
- **Built-in font.** Source Sans 3 Regular (SIL OFL 1.1), embedded in `Borealise.Engine.Graphics`, is used when no font is set.
- **Project placement.**
  - `Borealise.Engine.Graphics/Text`: fonts, atlas, layout and text drawing, usable by debug tools, world labels and loading screens without the UI.
  - `Borealise.Engine.UI`: elements, layout, input, widgets, styling, the UI renderer and serialization. It depends on Graphics, Input and Scenes, never on ImGui or Vulkan.

## Phases

| Phase | Content | Status |
|---|---|---|
| 0 | Audit and plan | done |
| 2 | Fonts (TTF and CFF OTF), fallback, GPOS kerning, glyph atlas with in-place updates, layout (wrapping, alignment, spacing, caret and hit testing), text drawing, built-in font | done |
| 1 | UI project: elements, context, units, layout engine, input capture, hit testing, events, focus | done |
| 3 | Widgets and styling | done |
| 4 | UI renderer: cached geometry, CPU clipping, statistics | done |
| 5 | Window: title, icon, sizes, fullscreen modes, VSync, DPI, project settings, runtime API | done |
| 6 | Splash and loading screens, staged scene loading with real progress | done |
| 7 | Editor integration (Play Mode), UI layouts (`.brlsui`), diagnostics | done |
| 8 | Samples and documentation | done (`samples/UIShowcase`) |

Text came first because every widget depends on it.

## Text

- **`Font`.** Loads `.ttf` (glyf outlines), `.otf` (CFF) and the first face of a `.ttc`. WOFF is rejected with a clear message. It exposes the family and style from the name table, and the weight and italic flag from OS/2. Missing glyphs go to `Fallbacks` in order, then to the same search for the character's plain form (`PlainLetters`: styled letters such as 𝙳𝚓𝚛𝚞𝚖 or ｆｕｌｌｗｉｄｔｈ in names and titles render as plain letters; the mathematical and fullwidth forms are mapped by the engine, so this works in a browser build too, which has invariant globalization and no NFKC; elsewhere any character whose NFKC form is one character), then to the operating system's fonts (`SystemFonts`: Chinese, Japanese, Korean and Thai from Windows', Android's, macOS' and common Linux font files, each loaded the first time a character needs it; none in a browser build), then to the font's own "missing" glyph. `Font.LoadDefault()` returns the built-in font.
- **`GlyphAtlas`.**
  - One rasterization per (font, glyph, quarter-pixel size).
  - Pages are filled shelf by shelf, from a CPU copy.
  - `Flush()` uploads one dirty rectangle per page and frame.
  - When `MaxPages` are full, the atlas is cleared and `Generation` increments.
- **`TextLayout`.** Lays out Unicode code points, including surrogate pairs:
  - kerning from the kern table and from GPOS;
  - letter, word and tab spacing, and line height;
  - word wrap at spaces (long words break where they overflow) and left, center or right alignment;
  - measurement, and caret and hit-test queries for editing.
- **`TextDrawing`.** `SpriteBatch.DrawText` draws world-space or pixel-camera text.
- **Limits.**
  - No complex shaping (Arabic, Indic) and no ligatures.
  - Glyphs of one size are cached per quarter pixel.
  - Color emoji fonts are not supported (glyphs are monochrome coverage).

## UI

Game code creates a context in the current scene and builds a tree of elements:

```csharp
var ui = UI.CreateContext();
var menu = ui.Root.AddChild(new Panel { Width = UIUnit.Percent(40), Layout = LayoutMode.Column, Gap = 8,
    Anchor = new Vector2(0.5f, 0.5f), Pivot = new Vector2(0.5f, 0.5f), StyleClass = "panel" });
menu.AddChild(new Button { Text = "Play", Action = "play" });
ui.OnAction("play", _ => SceneManager.LoadScene("Scenes/Level1.brls"));
```

- **`UISystem`.** One per scene, attached by the runtime (and by the editor in Play Mode). It owns the contexts. Each frame, before gameplay, it updates them from top to bottom by `SortOrder` and takes the keyboard and mouse they use away from gameplay (`InputState.CaptureForUI`). A key press the UI used (a handled key, Escape that let go of focus, Enter or Space on a focused button) stays hidden from gameplay until released (`InputState.TakeForUI`), so one Escape never closes a dialog and the menu behind it ([input](../engine/input.md)). A context with a modal layer open in its overlay (a dropdown's list, a dialog's scrim: `UIElement.ModalLayer`, `UIContext.Modal`) goes before all the others and draws above them, so a bar in a context sorted higher cannot take the clicks meant for a list that reaches under it. The debug overlay still comes first.
- **`UIContext`.**
  - `Root` holds the tree; `Overlay` holds dropdown lists and tooltips.
  - A tooltip (`UIElement.Tooltip`, after `TooltipDelay`, 0.35 s; at once when moving on from another within 0.3 s) is as wide as its text and sits above its element, or below when there is no room, with an arrow at the element's middle; it slides and fades in and out. A press closes it until the pointer leaves, and touch input never shows one (a tap leaves its hover behind).
  - Coordinates are logical pixels: window pixels divided by `Scale`. High-DPI framebuffers are handled through `FramebufferScale`.
  - Fit to the window: set `ReferenceWidth` (the width the interface was designed at) and `Scale` becomes the set
    zoom times `clamp(windowWidth / ReferenceWidth, MinFit, MaxFit)`. Defaults: `MinFit` 1 / 2.2 (never smaller),
    `MaxFit` 1 (never larger than designed), so a narrower window shows the same layout, smaller. Reads of `Scale`
    give the effective value, so input, text and screen-to-UI conversions follow it.
  - `FitDesign(size)` does both sides, for a window of any shape: longer against longer, and it grows on large screens too.
  - The context tracks focus (Tab and Shift+Tab), hover and pressed state.
  - Pointer events carry the keyboard modifiers (`Shift`, `Control`, `Alt`): Shift-click extends a text field's selection.
  - Text fields undo and redo (Ctrl+Z, Ctrl+Y or Ctrl+Shift+Z). Typing and deleting merge into one step per word, at most 100 steps are kept, and setting `Text` from code clears the history (`TextEditor.Undo`, `Redo`, `CanUndo`, `CanRedo`).
  - It raises `ActionInvoked`; `OnAction(name, handler)` binds behaviour by name.
- **Units.** `UIUnit`: pixels, percent of the parent and auto (`"120"`, `"50%"`, `"auto"`). `Thickness` is used for margin and padding.
- **Layout (`LayoutEngine`).**
  - Modes: `Absolute` (anchor, pivot and offsets), `Row`, `Column` and `Grid`.
  - Flex grow and shrink, down to min/max sizes.
  - Justify and align, gap, and a measure cache.
  - Layout runs only when something changed; element counts are taken in the same pass.
- **Events.** `PointerEntered`, `PointerExited`, `PointerPressed`, `PointerReleased` and `PointerClicked` bubble from the target to the root. `KeyPressed` and text input go to the focused element (`GotFocus`/`LostFocus`). The wheel scrolls the innermost `ScrollView` under the pointer. In a scene's UI, event handlers and actions run in the scene's context (`Time`, `Input` and `SceneManager` work), and a handler that throws is logged like a component callback (event 2000) instead of breaking the UI or the game.
- **Widgets.**
  - Display: `Panel`, `Label`, `Image`, `Separator`, `Tooltip`, `ProgressBar` (determinate or indeterminate).
  - Toggles: `Button`, `Checkbox`, `Toggle`, `RadioButton` (grouped).
  - Selection: `Slider`, `ScrollView` (wheel, drag, scrollbar; vertical, or sideways with `Horizontal` /
    `V.HorizontalScroll`), `Dropdown` (an image before each option with `OptionImages`, or `V.Dropdown(selected, [(text, image)])`: flags, logos). The wheel glides: each notch moves
    `TargetOffset` and the view eases toward it (`Smoothing` per second, 0 or `Design.ReducedMotion` jumps);
    `ScrollOffset` and the bar move at once. `Still` lays the content out as a plain column: with a header and a list
    in a still outer view the list scrolls, and swapping which of the two is still makes it one long page (a phone).
    `HugsContent` asks for the content's height and scrolls only with less; `ShowsBar` off leaves no strip for the bar.
  - Touch: a swipe belongs to the views under the finger when it went down, also after a refresh replaced the rows; up
    and down over a `Slider` scrolls and leaves its value. `UIContext.TouchTarget` is the least size of every focusable
    element (0: as laid out).
  - A `Label` line that does not fit ends in an ellipsis (`Ellipsis`, on by default).
  - Text: `TextField` and `TextArea` with a caret, selection, clipboard, max length, validation, placeholder and password.
- **Styling.**
  - Precedence: an element's own `Style`, then `StateStyles` (hover, pressed, focused, disabled, checked), then the context's `UITheme`.
  - Theme selectors: `"Button"`, `"Button:hover"`, `".panel"`, `".panel:focused"`.
  - `UITheme.Dark` and `UITheme.Light` are built in.
- **Fonts.**
  - `UI.LoadFont(asset, loaded, failed)` loads on a worker and calls back on the game thread, so it is safe to touch elements in the callback. `UI.LoadFontAsync` returns a task; do not touch elements from its continuation.
  - Elements without a font use the default font (`Font.LoadDefault()`).
- **Rendering (`UIRenderer`).**
  - Each context keeps its mesh cached. It is rebuilt only when something visible changed, the atlas was cleared, or the scale changed.
  - Text and shapes share the glyph atlas. Clipping is done on the CPU, so a typical UI is one draw call.
  - The UI draws after the scene and before the debug overlay.
- **Layouts (`.brlsui`).**
  - `UILayoutSerializer` saves and loads trees as JSON (schema 1). It writes only values that differ from the defaults.
  - Widget types come from an explicit registry: `UILayoutSerializer.Register<MyWidget>()`.
  - Properties are public settable values of supported types. Fonts and images are `asset:<guid>` references.
  - Unknown types, keys, properties, states and bad values are errors that give their JSON path. Newer schema versions are rejected.
  - Delegates are never serialized: behaviour binds through `Action` names.
  - `UI.LoadLayout(asset)` loads a layout asset. The importer records font and image dependencies, so exports pack them.

### Layouts in scenes

Layouts are made in the editor's [UI Editor](../editor/editor.md#ui-editor). A `UIDocument` component shows one in a scene:

- **Settings.** `Layout` (a `.brlsui` asset), `SortOrder` and `Scale`.
- **Lifecycle.** It loads in `Awake`, into its own context. Disabling the component hides the context; destroying it removes the context. A broken layout is logged and leaves an empty context.
- **Binding behaviour.** Game code binds actions in `Start`:

```csharp
var ui = GetComponent<UIDocument>()!.Context!;
ui.OnAction("resume", _ => ui.Visible = false);
```

- **Binding data.** `"bind"` entries map properties to names that game code sets with `UIDocument.Data.Set(...)`; see
  [data in layout documents](components.md#data-in-layout-documents).

#### A UI without code

The UI Editor's inspector links a layout to the open scene from lists. The layout keeps the names; the scene's `UIDocument` keeps the
objects behind them (`Values` and `Actions`), so one layout can serve several scenes.

- **Shows.** Choose an object, then one of its values: a public number, text, switch or choice of a component (`Player.Health`), or what
  an `Inventory2D` counts (`Inventory2D.coin`). A text shows numbers with at most two digits after the point. A bar takes a value and the
  highest one. **Visible when** shows the element while the value is on, or a number is not 0. A slider, a checkbox or a text field also
  writes the player's change back, when the value can be set.
- **When pressed.** A button can go to a scene (the open one starts again), show or hide a screen or any object, call a public method
  without parameters of a component (`Door2D.Open`), change the theme, or quit the game. Code that listens to the action's name still gets it.
- **Screen**, with the root selected: **Fits Every Screen** makes the layout smaller and larger with the window (`UIDocument.DesignedFor`, 1280 by 720
  for a layout put into the scene from the editor; without it sizes are pixels), **Starts Hidden**, **Opens With** a key that shows and hides it, and **Pauses The Game** while it
  shows. A pause menu is all three with Escape, and a **Resume** button that hides it. From code: `Show()`, `Hide()`, `Toggle()`, and a
  `Trigger2D` can switch it as well.

Values are read once a frame, after the scripts. A component that has names instead of properties offers them with `IGivesValues`.
A link to something that is gone is reported in the console and does nothing.

#### Themes of a game

**Theme** in the UI Editor's toolbar sets the look of every `UIDocument` screen at once: a color each for text, faint text, the accent,
buttons, windows, fields, borders and the shade behind a pause menu, and the border's width, rounding, text size and font.

- **New** begins with a ready one (Dark, Light, Forest, Candy, Arcade). A game can have several; it starts with the first (**Starts with it**).
- A button changes it in the game (**When pressed: Change the theme**, to one or to the next), or code does: `UI.Themes.Use("Light")`,
  `UI.Themes.Next()`. The player's choice is kept with `Save`.
- They are in `UIThemes.json`, an asset that is found by its name and always exported, with the fonts it uses. Without it screens have
  `UITheme.Dark`, as before.
- What an element has in its own **Style** goes over the theme. Panels take the theme's colors with the style classes `window`, `plate`
  and `shade`; `primary` makes a button stand out.

Examples:

- `samples/UIShowcase/Assets/UI/PauseMenu.brlsui`, shown by the "Pause Menu" object and bound in `Scripts/PauseMenu.cs`. Press P in the game to open it.
- `samples/Platformer/Assets/UI/Hud.brlsui` and `Pause.brlsui`, bound in `Scripts/GameUI.cs`:
  - The HUD shows collected coins and the mission's current objective, and a "Level complete" card with **Play again** and **Quit**.
  - Escape opens the pause menu (**Resume**, **Restart level**, **Quit**) and pauses the game with `Time.TimeScale = 0`.

## Window

Settings in the project's `window` section:

- `title`, `width`, `height`, `vsync`, `resizable`;
- `mode`: `windowed`, `borderless`, `fullscreen` or `borderlessFullscreen`;
- `icon`: a PNG asset path;
- `minWidth`, `minHeight`, `maxWidth`, `maxHeight`, `x`, `y`, `topMost`.

They are validated when the project loads. At runtime, `Application.Window` exposes:

- `Title`, `Mode`, `VSync`, `FrameRateLimit`, `UnfocusedFrameRateLimit`, `Resizable`, `TopMost`, `Position`;
- `Width`/`Height` and `FramebufferWidth`/`FramebufferHeight`;
- `SetSize`, `Center` and `SetIcon(asset)`.

Frame rate on a desktop:

- `FrameRateLimit` is the most frames a second: a number, `FrameRate.Display` (the rate of the monitor the window is on; on Wayland, which does not tell, of the fastest one) or `FrameRate.Unlimited`, the default. The loop sleeps until the next frame is due.
- `UnfocusedFrameRateLimit` lowers it while another window has the focus (0, the default, does not).
- `FrameWorkSeconds` is how long the last frame took to make, without the wait for the next one: a game that lowers its graphics on slow computers looks at this, not at the time between frames, which a limit makes long too. 0 on Android, in a browser and while minimized.
- A minimized window draws nothing and updates 30 times a second, so music, voice and the network go on.
- `VSync` leaves the pace to the display. On Wayland a hidden window then gets no frames at all and the whole game loop waits, so a game that must keep running limits its frames instead.

Android and browsers ignore both limits: the display paces the frames there.

`Application.OpenUrl(uri)` opens an http or https page in the player's default browser (anything else is refused and returns false).

`Application.RunInBackground = true` keeps the game updating, without drawing, while it is off the screen: on Android the host keeps the app alive with a notification ([Android export](../build-system/android-export.md)). Off by default, it costs battery.

`Application.Quit()` closes the game; in the editor, it stops Play Mode. Play Mode has no game window of its own (`Application.HasWindow` is false), so game code checks it before using `Application.Window`.

`Application.QuitAfterFade(seconds)` closes it after taking all audio down over that time: the scene's audio system
fades the mixer's master (it implements `IQuitFade`), the game keeps running meanwhile, and the window closes when it is
silent. A scene whose audio system does not take part quits at the end of the frame, as `Quit` does.

## Splash and loading screens

- **Staged loading.** Scenes load over several frames (`SceneLoadOperation`):
  - Workers read the scene file and decode the textures it references.
  - The game thread uploads the textures and deserializes the scene, within 6 ms per frame.
  - Progress counts completed steps. It is indeterminate until the amount of work is known, and is never invented.
- **While loading.** Gameplay is frozen and the window keeps presenting. The scene and its UI are not drawn until the load has finished; the loading screen appears at full opacity (no fade-in) and fades out over the loaded scene.
- **Failures.** A failed startup load ends the game with exit code 2. A failed later load is logged and keeps the current scene. A newer `SceneManager.LoadScene` replaces a load in progress.
- **`splashScreen`** (project file, off by default):
  - `background`, `backgroundImage`, `logo`, `title`, `subtitle`;
  - `minimumDuration`, `fadeIn`, `fadeOut`;
  - `skippable` (click, Space, Enter or Escape, once loading is done), `showProgress`;
  - at its foot, always: "Made with" over the Borealise.Engine wordmark (`EngineLogo`) who makes it and `borealise.app/engine` (`EngineCredits`), tinted with `foreground`. In browser builds the address on the start page is a link; it opens in a new tab and carries `?ref=game` and nothing else (no referrer), so visits from games can be counted but not the players or the game.
- **`loadingScreen`** (project file, on by default):
  - `title`, `background`, `foreground`, `accent`, `logo`, `font`;
  - `showProgress`, `showPercentage`, `tips`, `tipSeconds`;
  - `credits`: the people who made the game, a line over the engine's credits, which stand at the foot of this screen and of a browser build's start page.
  - It is shown for scene loads that are not hidden by the splash.
- **Game code.**
  - `LoadingScreen.Options` changes the defaults.
  - `LoadingScreen.Show(options)` returns a handle for the game's own work: `Report(progress, task)`, then `Dispose()` to fade out.
- Both screens are standalone UI contexts, so they draw before any scene exists.

## Editor and diagnostics

- **Play Mode.** Play scenes get a `UISystem` laid out to the Game view. The view draws the game UI over the scene, with the same input capture as the runtime.
- **Metrics.** UI metrics are reported only when the scene has a UI; otherwise they are `Unavailable`:
  - `ui.elements`, `ui.visible`, `ui.drawCalls`, `ui.quads`;
  - `ui.layoutPasses`, `ui.rebuilds`, `ui.textLayouts`;
  - `ui.glyphs`, `ui.atlasPages`.
- **Debug overlay UI window** (`window ui on`, runtime and Play Mode). Per context, it shows:
  - statistics, and the focused, hovered and pressed element;
  - the element tree with bounds, state, layout and clip;
  - outlines of all elements, the focused one, the hit-test target and the selected one;
  - the glyph atlas pages.

## Known limits

- **Whole-tree layout.** Any change that dirties layout (one label's text) lays out the whole context again.
  The pass is kept cheap instead:
  - each element keeps its resolved style until a style, theme selector, class, state or font changes (`UIStyle.Version`; its own `Style` counts for itself only);
  - measuring and arranging use loops, not LINQ, and keep measured sizes on the elements, not in a dictionary;
  - text keeps its last two layouts: wrapped text in a row is measured at two widths on every pass;
  - the list of elements to tick is gathered again only when the tree changed;
  - hit testing and painting walk the children without copying them.

  Measured on 1,600 elements (release build on a desktop), a pass takes about 0.55 ms (0.75 ms before the last three of
  these). A pass, a repaint and an idle frame allocate next to nothing. Incremental layout (only the dirty subtree) is
  the next step if big screens still need it.
- **Samples.** `samples/UIShowcase` covers every widget, async fonts, the window API, the splash and the loading screen in one project. The separate samples listed in the specification were not created.
