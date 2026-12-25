# {{Name}}

A to-do app made with Borealise.Engine. It is a program, not a game: no world, only an interface, and the window rests while nothing happens.

```bash
brls run .
brls build . --target win-x64       # or linux-x64, browser-wasm, android
```

| File | What is in it |
|---|---|
| `Scripts/App.cs` | Everything you see |
| `Scripts/Tasks.cs` | The tasks: adding, changing, saving, files |
| `Scripts/Look.cs` | Themes and colours |

What to change first:

- The lists: `Tasks.Lists`.
- The colours: `Look.Colors`.
- A new field of a task (a date, a note): add it to `TaskItem`, show it in `App.Row`. Old saves still load.

Ctrl+N writes a new task, Ctrl+Z brings back a removed one, and a list dropped on the window is added.
