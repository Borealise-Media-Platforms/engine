# Saving

`Save` keeps what a game wants to know next time: a best score, settings, a whole saved game. The code is the same on Windows,
Linux, Android and in a browser.

```csharp
Save.Set("best", 120);
var best = Save.Get("best", 0);          // 0 when nothing was kept, or something of another kind

var game = Save.Slot("Game 1");          // a saved game of its own
game.Set("hero", new Hero { Level = 3 }); // numbers, texts, lists, your own classes
foreach (var name in Save.Slots) { }      // "Game 1", ... without the main one
game.Clear();
```

- **When:** changes are written within half a second and when the game closes. `Save.Flush()` writes at once.
- **Values** are JSON (Newtonsoft, no type names). Public fields and properties of your classes are kept, references to objects of a scene are not: keep a name or a number instead.
- **Where:** `<local application data>/<game's name>/Saves/<slot>.save.json`. In a browser that folder is copied to the page's localStorage ([web export](../build-system/web-export.md)); files over 256 KB do not survive there.
- **Safe:** a file is written beside the old one and then takes its place; the one before stays as `.bak`. A file that cannot be read is renamed to `.broken` and the `.bak` is used. The files are plain text: players can change them.
- **In the editor** Play Mode keeps its own in `Library/Saves`. **Edit > Clear Saved Game** forgets them.
- **Hosts** call `Save.SetFolder` and `Save.Tick`. Without a folder (tests) values live in memory.
