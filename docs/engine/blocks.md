# Blocks

Objects of a game can be programmed by putting blocks together, without writing code. What the blocks become is a C# component
like any other: it stands in Add Component, its numbers in the Properties panel, and it is in every build, the browser and
Android included.

`brls new Fox --template blocks-2d` is a small finished game made only of blocks.

## Use it

1. In the editor choose **Blocks > Open Blocks...**. The page opens in your browser. Without an editor: `brls blocks <project>`.
2. **New object**, and a name: `Player`, `Coin`, `Door`. Put blocks under an event ("when the game starts", "when this touches Coin").
3. In the editor choose an object in the scene, press **Add Component** and type that name. Every object that has it does what the
   blocks say.

Everything is saved as you go, and the editor builds and reloads the scripts by itself. What is not finished is marked at its
block; until it is put right, the game keeps the last version that worked. **Show C#** shows the script.

A project without scripts gets its scripts project with the first object. The page speaks English, or Polish in a Polish browser.

## Good to know

| | |
|---|---|
| **Names** | "when this touches Coin" means every object called `Coin`, `Coin 2` or `Coin (3)` |
| **Variables of the object** | each object has its own; they are fields in Properties, so two slimes can have two speeds |
| **Variables of the game** | one for everybody, kept from scene to scene; "save" keeps one until the next time the game is played |
| **Messages** | "send the message" is heard by every object made of blocks, the sender too |
| **Waiting** | "wait" holds up only its own stack, in the game's time: it stands while the game is paused |
| **Space and Enter** | are also A and Start of a gamepad, and the buttons of `TouchControls` on a phone |
| **Standing on something** | needs a collider under the object; speeds need a `Rigidbody2D` |

## Blocks from your own scripts

Put `[Block]` above a public method and it is a block under **From my scripts**:

```csharp
public sealed class Door : Component
{
    [Block("open the door, %speed fast")]
    public void Open(float speed) { ... }

    [Block("the door is open")]
    public bool IsOpen() => _open;
}
```

`%` and a parameter's name is the place for it. Parameters and results can be `float`, `int`, `string`, `bool` and `GameObject`.
A method of a component gets a place for the object that has the component; a static one does not.

## Files

`Scripts/Blocks/Player.blocks.json` is the program and belongs in version control. `Player.cs` and `BlockObject.cs` (what stands
under all of them) are written from it: do not change them by hand. `brls blocks <project> --compile` writes them all again, for
example after an update of the engine, and fails when a block has a problem.

The page is served by the editor to this computer only and ends with it. It is made with
[Blockly](https://developers.google.com/blockly) (Apache 2.0), which comes with the engine: nothing is loaded from the internet.

The blocks are in `src/Tooling/Borealise.Engine.Build/Blocks/page/blocks.json`: the words, the places and the C# of each. A new one is a
line there; `BlockTests` compiles every one.
