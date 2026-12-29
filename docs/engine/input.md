# Input

Gameplay reads input in one of two ways:

- **Keys and buttons**, through the `Input` facade (`Input.GetKeyDown(Key.Space)`, `Input.GetAxis("Horizontal")`). This
  is quick for prototypes.
- **Actions**, through `Input.Action("jump")`. The game asks for "move" or "interact" instead of a key. Controls can be rebound,
  several devices can drive one action, and contexts decide what gets through.

## The UI takes input first

Before scripts run, the `UISystem` updates the game UI. Two things it handles hide input from gameplay for that frame:

- **Focus and pointer.** A focused text field takes the keyboard, and a pointer over UI takes the mouse
  (`InputState.CaptureForUI`). `InputState.TextEntry` tells hosts without a keyboard that a field wants text: the
  Android host shows the on-screen keyboard while it is true.
- **Keys the UI used.** Examples are Escape closing a dialog or letting go of a text field, Enter or Space clicking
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

## The project's actions

Make them in the editor's [Input tool](../editor/editor.md#input) and ask for them by name:

```csharp
var move = Input.Action("move").Vector;
if (Input.Action("jump").WasPressed) Jump();
```

A name the project does not have is an error that lists the names there are. The actions are kept in `Settings/Input.json`, which can be written by hand as well. A project
without the file works as before:

```json
{
  "schemaVersion": 1,
  "actions": [
    { "name": "jump", "kind": "button", "bindings": [ "keyboard/Space", "gamepad/A" ] },
    { "name": "move", "kind": "vector", "bindings": [
      { "up": "keyboard/W", "left": "keyboard/A", "down": "keyboard/S", "right": "keyboard/D" },
      { "x": "gamepad/LeftX", "y": "gamepad/LeftY", "deadZone": 0.25 } ] },
    { "name": "zoom", "kind": "axis", "bindings": [ { "less": "keyboard/Q", "more": "keyboard/E", "scale": 0.5 } ] }
  ]
}
```

- **Kinds:** `button`, `axis` (-1 to 1), `vector` (a direction, at most 1 long) and `delta` (movement as it comes, for a mouse look).
- **A control** is `device/control`; the [sources](#sources-and-discovery) list them. With settings of its own it is
  `{ "control": "gamepad/LeftTrigger", "scale": 1, "deadZone": 0.1 }`; `"vertical": true` puts it on the up and down of a vector.
- **`scale`** multiplies the value, and below zero turns it around. **`deadZone`** is how far a stick or trigger may be off its rest (0.2 without it).
- A build stops with `BRLB134` when the file cannot be read.
- `Input.Actions.Add` in a script still works. When the project has an action of that name, it returns the project's.

`WasPressed` and `WasReleased` work in `FixedUpdate` too: a press is seen by exactly one step, also when a frame has none or several.

### Let players change the controls

The engine does the listening, the names and the remembering; how the screen looks is up to the game.

```csharp
var actions = Input.Actions!;
foreach (var binding in actions.BindingsOf("jump"))
{
    ShowRow(actions.NameOf(binding), onClick: () =>
        actions.Listen(binding, changed => RefreshRows())); // null when the player gave up
}

resetButton.Clicked += () => actions.ResetToDefaults("jump"); // or ResetToDefaults() for all
```

- **`Listen`** waits for the next press and puts it there: a key or a mouse button for a key's place, the gamepad for a gamepad's (`anyDevice: true`: any). Escape or ten seconds
  end it. The game's actions rest while it waits, so the key that is chosen does nothing else.
- **`AlsoUsedBy`** says which other actions have the control, for a warning.
- A direction made of four keys has four bindings; their `PartOf(kind)` says which is up, left, down and right.
- What a player changed is kept with the game's saves and is back at the next start. Play Mode keeps it as well: an action rebound there
  does not follow the Input tool until it is reset.

### Hints and the device in use

- `Input.Hint("jump")` is the control's name for the device used last: "Space", or "A" after a gamepad button.
- `Input.LastDevice` is `KeyboardAndMouse`, `Gamepad` or `Touch`, to choose pictures by.

### Several players

`Input.Action("jump", player)` reads one player's gamepad, for up to four on one screen. Player 0 is the first and has the keyboard and
mouse as well. `Input.Actions.Player(1)` has the settings: `Gamepad` (which one) and `UsesKeyboard`. `Input.Gamepads` lists the four
places; a gamepad keeps its place while others come and go. `Input.Action("jump")` without a player hears them all.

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
var interact = input.Add("interact", InputActionKind.Button, new InputBinding("", "keyboard", "E"));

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

The engine ships four sources:

- `keyboard` (priority 100, required). Its controls are `Key` names.
- `mouse` (priority 90). Its controls are `Left`, `Right`, `Middle`, `DeltaX`, `DeltaY`, `ScrollX` and `ScrollY`.
- `gamepad` (priority 80). Its controls are `GamepadButton` names, `LeftX`, `LeftY`, `RightX`, `RightY`, `LeftTrigger` and
  `RightTrigger`.
- `touch` (priority 95). Its controls are `Press`, `TwoFingers`, `DragX`, `DragY`, `SwipeLeft`, `SwipeRight`, `SwipeUp` and `SwipeDown`.

While something listens, `KeyboardInputProcessor.KeyPressed` reports every key pressed that gameplay may see. A rebinding screen uses it to wait for the next key without polling the device.

### Touch

- **`Input.MouseLocked = true`** hides the cursor and holds it, for a view the mouse turns: `Input.MouseDelta` says how far it moved, also at the
  window's edge. A browser does it only after a click, and Escape ends it there; the game gets that Escape too. In the editor's Game tab
  the cursor stays free. While there is something to click, call `Input.NeedPointer()` every frame: the cursor comes back for as long.
- `Input.Touches` lists every finger: `Id`, `Position` (window pixels, like the mouse), `Delta`, `Start` and `Phase` (`Began`, `Held`, `Ended`). A tap shorter than a frame is still seen down, then up. The first finger is the left mouse button as well, so games made for a mouse work. Android and browsers report fingers.
- **`TouchControls`** (a component of the UI module) puts a stick and buttons on the screen of a phone. To the game they are a gamepad (`InputState.SetScreenGamepad`): one played with `GetAxis` and `GetGamepadButtonDown` needs no other code. `LeftStick`, `RightStick`, `Buttons`, `Labels`, `Size`, `Opacity` and `AvoidsCutouts` (off a phone's camera and corners, on by default) are its settings; `Show = Always` shows them on a computer too, with the mouse as a finger. Turn the component off while a menu is open.

### Gamepad

`Input.GetAxis("Horizontal")` and `"Vertical"` include the left stick and the D-pad, so a game that moves by them works with a
gamepad as it is. The rest is on the facade: `Input.GetGamepadButtonDown(GamepadButton.A)`, `Input.RightStick`,
`Input.RightTrigger`, `Input.GamepadConnected`.

- **Which one:** these read the first connected one; `Input.Gamepads` has all, up to four. A gamepad needs a known layout (GLFW's database on Windows and Linux, the browser's
  "standard" mapping on the web). Buttons are named by place, as on an Xbox one; sticks have +Y up and a dead zone of 0.2.
- **Menus** of the game's UI can take the left stick, the D-pad, A and B while they are open ([UI](../ui/ui-system.md)): the game then reads them as let go (`InputState.TakeForUI(GamepadButton)`, `TakeStickForUI`).
- **Browsers** show a gamepad to the page only after one of its buttons was pressed.
- **Android** takes gamepads by Bluetooth or cable; the D-pad may come as buttons or as a stick, both work.

### Rumble

```csharp
Input.Rumble(0.6f);                 // a hit: both motors for 0.2 seconds
Input.Rumble(0.2f, 0f, 1.5f);       // an engine: the heavy one only, for 1.5 seconds
Input.Actions!.Player(1).Rumble(1f, 1f);
```

- `Input.Rumble` shakes the gamepad only while it is what the player uses, not one that lies on the table beside a keyboard.
- A new call takes the place of the last. One lasts 5 seconds at most; losing the focus ends it.
- **`Input.RumbleStrength`**, 0 to 1, is for the game's options. Give the players a way to turn it off.
- **Where:** Xbox gamepads on Windows, those the kernel can shake on Linux (when the player may open the device), Chrome, Edge and Safari, and Android
  (with one strength for both motors). Everywhere else nothing happens.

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

`ResetToDefaults()` returns to the defaults. The engine keeps what players changed by itself; `Configuration` is there for a game that
keeps it in its own settings.
