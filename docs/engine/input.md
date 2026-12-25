# Input

Gameplay reads input in one of two ways:

- **Keys and buttons**, through the `Input` facade (`Input.GetKeyDown(Key.Space)`, `Input.GetAxis("Horizontal")`). This
  is quick for prototypes.
- **Actions**, through `Input.Actions`. The game asks for "move" or "interact" instead of a key. Controls can be rebound,
  several devices can drive one action, and contexts decide what gets through.

## The UI takes input first

Before scripts run, the `UISystem` updates the game UI. Two things it handles hide input from gameplay for that frame:

- **Focus and pointer.** A focused text field takes the keyboard, and a pointer over UI takes the mouse
  (`InputState.CaptureForUI`). `InputState.TextEntry` tells hosts without a keyboard that a field wants text: the
  Android host shows the on-screen keyboard while it is true.
- **Keys the UI used.** Examples are Escape closing a dialog or letting go of a focused field, Enter or Space clicking
  a focused button, and any key a handler marked `Handled`. These keys stay hidden from gameplay until they are
  released (`InputState.TakeForUI`).

Touch screens report a finger as the mouse's left button. `Input.PointerIsTouch` (`InputState.PointerIsTouch`) says
whether the last press came from a finger: always on Android, and in a browser when the pointer event was not a mouse.
Show touch-only controls by it, not by the platform, since a desktop browser has a mouse.
`Application.TouchScreen` (`InputState.TouchScreen`, set by the host) is known before any touch: the device's main
pointer is a finger. Android sets it; a browser asks the `(pointer: coarse)` media query, which also knows an iPad
(its user agent says Mac). Lay out touch controls and tap hints by it.

So one press never acts twice. The first Escape closes the dialog or blurs the field. The next Escape reaches the game,
which can then close its menu.

## Actions (`Borealise.Engine.InputActions`)

| Type | Role |
|---|---|
| `InputManager` | Holds the actions and runs once a frame, before scripts (`Scene.Actions`, updated in `Scene.Update`). |
| `InputProcessor` | One input source, which reads its own device and feeds its bound controls. |
| `InputProcessorAttribute` | Marks a source for discovery: `[InputProcessor("keyboard", Priority = 100)]`. |
| `InputProcessorRegistry` | Finds, builds and starts the sources, and reports the broken ones. |
| `InputAction` | `Vector`, `Value`, `IsHeld`, `WasPressed`, `WasReleased`, `Available`. |
| `InputBinding` | `new("move", "keyboard", "W", Scale: 1, Component: 1)`. |
| `InputContext` | A mode of play (menu, chat, modal) that lets some actions through and blocks the rest. |
| `InputConfiguration` | The player's rebound controls and the sources they turned on or off, saved by the game. |

```csharp
var input = Input.Actions!;
var move = input.Add("move", InputActionKind.Vector,
    new("", "keyboard", "D"), new("", "keyboard", "A", -1f),
    new("", "keyboard", "W", 1f, 1), new("", "keyboard", "S", -1f, 1));
var interact = input.Add("interact", InputActionKind.Button, new("", "keyboard", "E"));

// in Update
body.Velocity = move.Vector * speed;
if (interact.WasPressed) TryInteract();
```

### A frame

The manager runs these steps once a frame:

1. Each enabled source with its device present feeds the value of every bound control (`InputFrame.Feed`).
2. Values add up per action, across sources, so opposite keys cancel out. The action's kind then shapes the sum:
   - `Button`: held at 0.5 or more.
   - `Axis`: clamped to [-1, 1].
   - `Vector`: each component clamped, and the length kept to at most 1.
   - `Delta`: left as fed, for mouse look.
3. The active contexts decide which actions are available. They are asked from the highest priority down:
   - A context that lists the action, or lists none, lets it through.
   - A blocking context that does not list it hides it.
   - With no active context, everything gets through.

   A hidden action reads as released. A control still held when its action comes back is not a new press.
4. The highest-priority source that received meaningful input this frame becomes `CurrentMethod`, and the previous one
   becomes `LastMethod`. A connected device that is not used changes nothing. `MethodChanged` is raised when the method
   changes.

Every script in the frame sees the same action state, and `WasPressed` lasts one frame. `Reset()` releases every
action until its controls are let go, for example when the window loses focus.

### Sources and discovery

The engine ships three sources:

- `keyboard` (priority 100, required). Its controls are `Key` names.
- `mouse` (priority 90). Its controls are `Left`, `Right`, `Middle`, `DeltaX`, `DeltaY`, `ScrollX` and `ScrollY`.
- `gamepad` (priority 80). Its controls are `GamepadButton` names, `LeftX`, `LeftY`, `RightX`, `RightY`, `LeftTrigger` and
  `RightTrigger`.

While something listens, `KeyboardInputProcessor.KeyPressed` reports every key pressed that gameplay may see. A rebinding screen uses it to wait for the next key without polling the device.

### Touch

- **`Input.MouseLocked = true`** hides the cursor and holds it, for a view the mouse turns: `Input.MouseDelta` says how far it moved, also at the
  window's edge. A browser does it only after a click, and Escape ends it there; the game gets that Escape too. In the editor's Game tab
  the cursor stays free. While there is something to click, call `Input.NeedPointer()` every frame: the cursor comes back for as long.
- `Input.Touches` lists every finger: `Id`, `Position` (window pixels, like the mouse), `Delta`, `Start` and `Phase` (`Began`, `Held`, `Ended`). A tap shorter than a frame is still seen down, then up. The first finger is the left mouse button as well, so games made for a mouse work. Android and browsers report fingers.
- **`TouchControls`** (a component of the UI module) puts a stick and buttons on the screen of a phone. To the game they are a gamepad (`InputState.SetScreenGamepad`): one played with `GetAxis` and `GetGamepadButtonDown` needs no other code. `LeftStick`, `RightStick`, `Buttons`, `Labels`, `Size` and `Opacity` are its settings; `Show = Always` shows them on a computer too, with the mouse as a finger. Turn the component off while a menu is open.

### Gamepad

`Input.GetAxis("Horizontal")` and `"Vertical"` include the left stick and the D-pad, so a game that moves by them works with a
gamepad as it is. The rest is on the facade: `Input.GetGamepadButtonDown(GamepadButton.A)`, `Input.RightStick`,
`Input.RightTrigger`, `Input.GamepadConnected`.

- **One gamepad:** the first connected one with a known layout (GLFW's database on Windows and Linux, the browser's
  "standard" mapping on the web). Buttons are named by place, as on an Xbox one; sticks have +Y up and a dead zone of 0.2.
- **Browsers** show a gamepad to the page only after one of its buttons was pressed.
- **Not yet:** Android, several gamepads, rumble, and Play Mode in the editor (its window has no GLFW behind it).

To add a source, write a class that derives from `InputProcessor` and add the attribute. Nothing else needs editing.
At start, the host calls `SceneInputActions.Create`, which does the following once per run (or once per Play Mode
session):

1. Scans the loaded assemblies that reference `Borealise.Engine.Input`. The marked types of each assembly are cached.
2. Orders the marked types by priority, then by full type name.
3. Skips, and reports, types that are not concrete processors and ids that are already taken.
4. Builds each source with the public constructor that takes the most parameters the services can all provide. With
   no services, it uses the parameterless constructor.
5. Calls `Initialize()`. A source that throws is left out.

Every problem is logged once, under the `Input` logger. A failure of a `Required` source is logged as critical.

Trimmed and AOT builds can lose types that are only found by reflection. Register those sources with
`InputProcessorRegistry.Register(processor, id, priority)` instead.

### Configuration

`InputManager.Apply(configuration)` rules:

- A binding in the configuration replaces all the default bindings of its action.
- A binding that names an unknown action, source or control, or has a bad component or scale, is dropped and listed in
  `Problems`.
- A control that drives two actions is reported, but kept.
- A required source stays enabled, and an unsupported source stays disabled.

`ResetToDefaults()` returns to the defaults. `Configuration` is what the game saves in its own settings.
