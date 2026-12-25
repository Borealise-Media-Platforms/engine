# {{Name}}

A finished game in 3D: light every lantern on the island, then leave through the gate. Guards walk around, see you and come after you.
W A S D walks, Shift runs, Space jumps, the mouse looks around and its wheel brings the camera nearer. On a gamepad the sticks and A.

## Change something first

1. **Look through the player's eyes.** Choose `Main Camera` in the editor and set `Distance`, `Min Distance` and `Max Distance` of
   `Camera Follow 3D` to 0. Now it is a first-person game.
2. **How it feels.** Choose `Player`: `Speed`, `Run Speed` and `Jump Height` of `Walker 3D`.
3. **A guard.** Choose `Guard 1`: `Sight` of `Agent 3D` is how far it sees, `Points` where it walks. Copy it for one more.
4. **The island.** Everything is boxes. Move them, add some: the guards find the new way by themselves.

## Where things are

| Script | What is in it |
|---|---|
| `Scripts/Game.cs` | lanterns, hearts, winning and losing |
| `Scripts/Player.cs` | getting hurt, falling into the water |
| `Scripts/Guard.cs` | catching the player |
| `Scripts/Things.cs` | the lanterns, the heart, the gate |
| `Scripts/Screens.cs` | the title, the hearts, pause and the end |

Walking, the camera and finding the way are parts of the engine: Walker 3D, Camera Follow 3D and Agent 3D.
Sounds and pictures were made for this template and are yours to use, like the rest of it (MIT licence).
