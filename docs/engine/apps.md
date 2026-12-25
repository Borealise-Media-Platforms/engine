# Apps

Not everything is a game. The **app** profile is for a program with an interface: a tool, a launcher, a planner, a player.
You get the engine's [UI](../ui/components.md) with its design, animations and [signals](../ui/reactivity.md), saving, sound, files
and network, and the same exports as games: Windows, Linux, Android and the browser. There is no 2D or 3D world in it.

```bash
brls new Plan --profile app && brls run Plan          # a text and a button
brls new Todo --template tasks-app && brls run Todo   # a finished to-do app
```

The project hub offers both under **App**. `tasks-app` has a side bar that moves to the top on a phone, search, a dialog, a light and
a dark theme, animations, saving, and opening and writing files, in three commented scripts.

## An interface

A component mounts it once. What reads a signal inside `() =>` follows it; nothing is refreshed by hand.

```csharp
public sealed class App : Component
{
    private readonly Signal<int> _count = Signal.Create(0);

    public override void Start() => UI.CreateContext().UseDesign().Mount(() =>
        V.Column(
            V.Text(() => $"Pressed {_count.Value} times."),
            V.Button("Press me", onClick: () => _count.Value++))
        .Gap(16).Center().Fill().Background(t => t.Void));
}
```

`Design.Current.Value = DesignTokens.Light()` makes it light at once, `DesignTokens.Midnight()` dark; `with { Accent = ... }` changes a colour.

## It rests

An app draws only when its interface changed, moves, or was resized. In between, a desktop window sleeps until something happens to
it, and still updates ten times a second for clocks and answers from the network. Animations run at the full rate.

- `Application.RequestFrame()` draws the next frame although no element changed: for a texture you write to yourself. Ask every
  frame as long as it moves.
- `"window": { "drawOnDemand": false }` in the project file turns it off; `true` turns it on for a game that is only an interface.
- On Android and in a browser the system keeps its own rhythm: updates go on, drawing is skipped.

## Files

```csharp
if (FileDialog.Available && await FileDialog.OpenAsync("Open a picture", new FileKind("Pictures", "png", "jpg")) is { } path)
{
    Show(File.ReadAllBytes(path));
}
```

`SaveAsync` asks where to write and adds the first extension when none was typed. Both give null when the user changed their mind. They
are the system's own windows: on Windows always, on Linux through `zenity` or `kdialog`. In a browser and on Android there are none:
hide the button when `FileDialog.Available` is false.

`Application.FilesDropped` tells which files were dropped on a desktop window. Remove your handler in `OnDestroy`.

What the app itself remembers belongs in [Save](saving.md).

## The window

`window` in the project file has `width`, `height`, `minWidth`, `minHeight`, `resizable` and `icon`. On Android an app turns with the
phone; games stay in landscape. `UIContext.Size` is the room there is: `tasks-app` changes its layout below 720.

## What it is not

The widgets are drawn by the engine, not by the system: they look the same everywhere, and screen readers do not see them. An export
carries the runtime, so it is larger than a small native program. For a document full of text and links, a web page is the better tool.
