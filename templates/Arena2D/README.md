# {{Name}}

A finished game seen from above: five waves of enemies, the last with a boss. Move with W A S D or the arrows, shoot with the
mouse, dash with Shift. Holding Space aims by itself. On a gamepad the sticks move and shoot, B dashes.

## Change something first

1. **The waves.** Open `Scripts/Waves.cs`: every text in `Plan` is a wave, every letter an enemy. Write `"cccccccccc"` and save;
   the editor takes the change over by itself.
2. **How it feels.** Open the project in the editor, choose `Player` on the left and change `Speed` or `Shots Per Second` on the
   right, while the game plays if you like.
3. **An enemy.** In the Project panel open `Assets/Prefabs/Chaser` and give it more `Health`, or another picture.
4. **The room.** Choose `Walls` on the left, press B and paint.

## An enemy of your own

Copy a class in `Scripts/Enemies.cs`, give it a new name and say in `Move` where it goes. Copy a prefab, put your class on it
instead of the old one, and give it a letter in `Scripts/Waves.cs`.

## Where things are

| Script | What is in it |
|---|---|
| `Scripts/Controls.cs` | every key, mouse and gamepad button |
| `Scripts/Player.cs` | moving, aiming, shooting, dashing |
| `Scripts/Enemies.cs` | what each enemy does |
| `Scripts/Waves.cs` | who comes when |
| `Scripts/Shot.cs` | shots and hearts to pick up |
| `Scripts/Game.cs` | points, combo, hearts, winning and losing |
| `Scripts/Screens.cs` | the title, the points, pause and the end |

`brls run .` plays it, `brls build . --configuration release` makes the game you can give away.
Pictures and sounds were made for this template and are yours to use, like the rest of it (MIT licence).
