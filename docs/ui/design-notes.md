# Game UI: design notes

The audit and the decisions from before the UI was built (November 2026), kept for their reasons. How it works today is in
[game UI](ui-system.md).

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
