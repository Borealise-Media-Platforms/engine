# {{Name}}

A finished little platformer. Run with A and D or the arrows, jump with Space, land on the slimes. A gamepad works too, and on a phone a stick and buttons appear.

## Change something first

1. **How the fox moves.** Open the project in the editor, choose `Player` on the left and change `Speed` and `Jump Speed` on
   the right. You can do it while the game plays.
2. **The level.** Choose `Ground` on the left, press B and paint. `Coin 1`, `Slime 1`, `Moving Platform 1` and the rest: click
   one, Ctrl+D makes a copy, drag it where you want it. How far a slime walks and where a platform goes are its settings.
3. **The words.** Choose `Game`: title, story and the level's name are settings of `Screens`.
4. **The pictures.** Paint over the files in `Assets/Textures` in any program. The fox is a row of 16 x 16 pictures.

## Another level

Copy `Assets/Scenes/Level2.brls` in the editor's Project panel, change it, and choose the new one as `Next Level` on the object
`Game` of the level before it. A level without a next one is the last: its flag wins the game.

## Where things are

| Script | What is in it |
|---|---|
| `Scripts/Controls.cs` | every key and gamepad button |
| `Scripts/Player.cs` | running, jumping, getting hurt |
| `Scripts/Things.cs` | coins, slimes, spikes, moving platforms, checkpoints, the flag |
| `Scripts/Game.cs` | points, hearts, winning and losing |
| `Scripts/Screens.cs` | the title, the points, pause and the end |

`brls run .` plays it, `brls build . --configuration release` makes the game you can give away.
Pictures and sounds were made for this template and are yours to use, like the rest of it (MIT licence).
