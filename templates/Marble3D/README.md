# {{Name}}

A finished game in 3D: roll the marble to the goal, over bridges, a ferry and a sweeper. Roll with W A S D or the arrows, hop with
Space, turn the view with Q and E, start over with R. A gamepad works too. Three stars: the goal, every crystal, under a minute.

## Change something first

1. **How the marble rolls.** Open the project in the editor, choose `Marble` on the left and change `Push`, `Top Speed` or `Jump
   Speed` on the right, while the game plays if you like.
2. **The course.** Click a crystal or a block, Ctrl+D makes a copy, drag it along the arrows. `Ferry` and `Sweeper` have their way
   and their speed as settings. Whatever has a Box Collider can be rolled on.
3. **The colors.** The files in `Assets/Materials` are the surfaces: choose one and change `Base Color`, or `Emissive Color` to make
   it shine.
4. **The time for a star.** `Par Seconds` on the object `Game`.

## Where things are

| Script | What is in it |
|---|---|
| `Scripts/Controls.cs` | every key and gamepad button |
| `Scripts/Marble.cs` | rolling, hopping, falling |
| `Scripts/Things.cs` | crystals, movers, sweepers, jump pads, checkpoints, the goal |
| `Scripts/Game.cs` | time, crystals, stars |
| `Scripts/Screens.cs` | the title, the clock, pause and the end |
| `Scripts/View.cs` | the camera |

`brls run .` plays it, `brls build . --configuration release` makes the game you can give away.
Pictures and sounds were made for this template and are yours to use, like the rest of it (MIT licence).
