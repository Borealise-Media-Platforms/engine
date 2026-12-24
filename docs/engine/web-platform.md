# Web platform

`Borealise.Engine.Platform.Web` runs the game loop on a web page. `WebWindow` implements `IGameWindow` on a `<canvas>`,
and the `web` namespace of the host's one script, `brls.js` (`web/src/platform`, see
[web export](../build-system/web-export.md#the-script)), is its browser side. It pairs with the [WebGL2 backend](../graphics/webgl.md).

```csharp
await WebGLGraphicsDevice.ImportAsync();
await WebWindow.ImportAsync();
var window = new WebWindow("canvas-id", new GameWindowOptions { Title = "My game" });
await window.RunAsync(game); // the browser calls back on each animation frame; completes when the window closes
```

In `IGameLoop.Load`, create the device with `WebGLGraphicsDevice.Create(((WebWindow)window).CanvasId, ...)`.
Exported games do all of this through `GameApplication.RunAsync`, with a window factory ([web export](../build-system/web-export.md)).

## The frame loop

The browser owns the loop. `RunAsync` calls `IGameLoop.Load`, then `requestAnimationFrame` calls back once per display
frame. A hidden tab gets no `requestAnimationFrame`, so a game connected to a game server would stop sending
keep-alives and be dropped after `GalaxyConstants.WebSocketTimeoutMilliseconds`. While `document.hidden`, a timer in a
Web Worker runs frames instead, at 4 Hz. A page timer would not do: browsers throttle it to once a second, and to once
a minute after five minutes hidden. iOS Safari freezes a hidden page completely, so there the game must rejoin on its
return (Borealise: `WakeRejoin`). Each callback does the following:

1. Starts the input frame.
2. Drains the queued DOM events.
3. Calls `IGameLoop.Resize` when the canvas size changed.
4. Runs `GameFrames.Run`.

`Close` stops the loop, calls `IGameLoop.Unload`, and completes the task `RunAsync` returned. An exception thrown in a frame
does the same, and the task faults with that exception.

## Input and size

DOM events queue in JavaScript. One call per frame copies them into an Int32 buffer; `WebEvents` lists the layout.

- **Keys** map by `KeyboardEvent.code` (layout-independent, like desktop key codes). Text comes from `KeyboardEvent.key`.
  The page's default action is prevented for game keys, but not with Ctrl or Cmd held, nor for F5, F11 and F12.
- **Mouse** uses pointer events on the canvas. The position is in CSS pixels from the canvas's top-left corner.
  The right-click menu is suppressed.
- **Wheel**: one notch scrolls 1, and up is positive, as on the desktop.
- **Text fields**: a visually hidden `<input>` (real size, opacity 0, never `display:none`) mirrors the game UI's focused
  field (`InputState.TextEntry`). It is named after that field's placeholder (`aria-label`, `placeholder`) and becomes
  `type=password` for a password field, so screen readers and automation reach it: Playwright's
  `getByPlaceholder('you@example.com').fill(...)` types into the game's field after Tab has focused it. A tap on a
  phone focuses it, which opens the on-screen keyboard. Text that comes without a usable `keydown` (Android keyboards,
  `fill()`, IME composition) is read from its `input` and `compositionend` events. While it has focus the page's body
  takes the visual viewport (the part above the on-screen keyboard, which Chrome and Safari lay over the page), so the
  canvas shrinks and a field at the bottom of the game's UI stays in sight. Where that part is wider than high (a phone
  on its side) it is too low to lay a game out in: the page keeps its size and moves up until the field clears the keyboard.
- **Focus**: losing it releases every key and button.
- **Back**: the browser's back button and edge swipe are Escape to the game (one history entry of the page's own is made
  on a touch or key); a second back with no touch in between leaves the page.
- **Sound**: resumed on every gesture, and when the page is back in front after a lock, a call or another app. Safari's
  silent switch does not mute it (`navigator.audioSession`).
- **Size**: the framebuffer is the canvas's CSS size times `devicePixelRatio`. `WindowWidth` and `WindowHeight` are the
  CSS size. The page's layout sizes the canvas.

## What the browser does not allow

- **Clipboard**: reading it only works inside a paste event, so `ClipboardText` returns the text pasted last, or null.
  Setting it writes to the system clipboard.
- **Fullscreen**: any mode other than windowed asks for fullscreen. Browsers grant it only during a click or key press.
- **Window placement**: `Position`, `TopMost`, `Center`, `SetIcon`, `SetSizeLimits` and `Resizable` do nothing,
  because the page owns layout. `SetSize` sets the canvas's CSS size.
- **Closing**: `CloseRequested` is never asked.
