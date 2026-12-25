# {{Name}}

A little platformer made of blocks, without a line of code. Run with A and D or the arrows, jump with Space, land on the slimes.
A gamepad works too, and on a phone a stick and a button appear.

## Change something first

1. Open the project in the editor and choose **Blocks > Hero** in the menu (or run `brls blocks .`). The blocks open in your browser.
2. Find "set the upward speed of this object to 13" under "when the key space is pressed", write 18 instead, and press Play in
   the editor. The fox jumps higher.
3. Choose **Coin** on the left. Every coin in the level does what stands there.

Everything is saved as you go.

## Something new

- **A new thing in the level.** Click a coin in the editor, Ctrl+D makes a copy, drag it where you want it.
- **A new kind of thing.** In the blocks press **New object** and give it a name, like `Bouncer`. Put blocks together. In the
  editor choose an object, press Add Component and type `Bouncer`.
- **More than the blocks have.** Write a method in C# in `Scripts`, put `[Block("open the door, %speed fast")]` above it, and it
  is a block under "From my scripts".

## Where things are

| Blocks | What is in them |
|---|---|
| `Hero` | running, jumping, coins, slimes, getting hurt, lives |
| `Coin` | coins that breathe |
| `Slime` | walking to and fro |
| `Flag` | points on the screen, the end, the best score |

**Show C#** on the Blocks page shows the script the blocks become: a good way to learn it. The scripts are in `Scripts/Blocks`; do
not change them by hand, the blocks write them again.

`brls run .` plays it, `brls build . --configuration release` makes the game you can give away.
Pictures and sounds were made for this template and are yours to use, like the rest of it (MIT licence).
