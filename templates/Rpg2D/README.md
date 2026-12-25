# {{Name}}

A small role-playing game that is finished: a village without its light, a forest, a cave. Walk with W A S D or the arrows, talk
and fight with Space. A gamepad works too, and on a phone a stick and a button appear. It takes about ten minutes.

## Change something first, without code

1. **What people say.** Double-click `Assets/Dialogs/Elder.txt` in the editor: the conversation opens as a graph, with a button to
   try it. It is a text file: a line is `Name: what they say`, a line with `*` is an answer. Save, play, talk to Elder Wren.
2. **Somebody new.** In the editor select `Pim`, press Ctrl+D, drag the copy somewhere, and give it another file as
   `Conversation`. New text files go into `Assets/Dialogs`.
3. **The map.** Select `Ground`, press B and paint. What nobody can walk through is on `Solid`.
4. **The pictures.** Paint over the files in `Assets/Textures`. A person is nine pictures of 16 x 16: down, up and to the right,
   standing and two steps each.
5. **The opening.** Select `Opening` and look at the Timeline under the scene. Drag the bars, press its play button.
6. **Another language.** `Assets/Texts.csv` opens in any spreadsheet: a column for each language. Write `de` into the first row and
   fill the column. `brls texts .` adds what is new in the conversations.

## How a conversation is written

```text
// a note for yourself
[met_pim] -> again                 only when that has happened: go to the part "again"

Pim: Hello! Who are you?
* A friend. -> friend              an answer, and the part it leads to
* Nobody. -> end

== friend                          a part
Pim: Then take this.
give key                           you carry a key now. Also: take key, give mushroom 2
set met_pim                        remember that it happened

== again
[key] Pim: Do you still have the key?
[not key] Pim: You gave it away?
```

Conditions: `met_pim`, `not met_pim`, `mushroom >= 3`, `mushroom < 3`, and several with `and` between. The Console names the
file and the line when something in it is wrong.

**Signs, chests, gates and mushrooms are conversations too** (`Talker`). What appears or disappears has `Shown When` with a
condition: the gate is there while `not gate_open`. That is enough for most quests.

## Another place

Copy a scene in the editor's Project panel. In it, change the map, and give an `Exit` the scene it leads to and the name of the
object there where the hero appears.

## Where things are

| Script | What is in it |
|---|---|
| `Scripts/Controls.cs` | every key and gamepad button |
| `Scripts/Journey.cs` | hearts, where the hero goes on, saving |
| `Scripts/Hero.cs` | walking, talking, the sword, getting hurt |
| `Scripts/Things.cs` | people and things to talk to, exits, shadows, hearts |
| `Scripts/View.cs` | who is in front, daylight at the end |
| `Scripts/Screens.cs` | hearts, the title and the end |

`brls run .` plays it, `brls build . --configuration release` makes the game you can give away.
What has happened (`Story`), conversations, the opening and the languages are parts of the engine: its page "Telling a story".
Pictures, sounds and words were made for this template and are yours to use, like the rest of it (MIT licence).
