# Telling a story: conversations, cutscenes, languages

Four things that belong together: `Story` remembers what has happened, a **conversation** asks and changes it, a **cutscene** plays by
itself, and `Language` says all of it in the player's language. The template `rpg-2d` uses every one of them.

## Conversations

A conversation is a text file under `Assets`. In the Project panel: right-click, **Create > Conversation**.

```text
// a note for yourself
[met_pim] -> again                 only when that has happened: go to the part "again"

Pim: Hello! Who are you?
* A friend. -> friend              an answer, and the part it leads to
* Nobody. -> end                   "end" ends the conversation

== friend                          a part
Pim: Then take this.
give key                           one key more in the story. Also: take key, give mushroom 2
set met_pim                        remember that it happened. Also: set door 3

== again
[key] Pim: Do you still have the key?
[not key] Pim: You gave it away?
```

Conditions: `met_pim`, `not met_pim`, `mushroom >= 3`, `mushroom < 3`, and several with `and` between. They stand in front of any line,
answers too. What is wrong in a file is named in the Console with its line, and only that line is left out.

**In the editor** a double-click opens the file as a graph: a box for each part, lines for where it leads. Drag from a box's dot to
another box for an answer that leads there, or to an empty place for a new part. On the right are the lines of the selected part, with
buttons for what a line can be, and **Try it from here** holds the conversation without starting the game. The file stays an ordinary
text file; where the boxes stand is kept in its `.meta`.

**In the game**, without code: put the component **Talk** on the one who speaks and give it the conversation. When the object in `Who`
(the player) is within `Reach` and the player presses Space, E, Enter or a gamepad's A, it begins. `At Start` begins it with the scene.
`Part` begins at another part, `Tag` is a word that replaces `{tag}` in the file, so that one file does for every chest.

From a script:

```csharp
var text = GameObject.Scene.TextAssets!.ReadText(ElderFile, AssetTypes.Text);   // an AssetRef field of the script
await ConversationBox.Show(new Conversation(text, "Elder"));   // goes on when it is over
```

`ConversationBox` is the box at the bottom of the screen; there is one without doing anything. Put the component on an object to change
its speed, its width or whether the game stands still meanwhile. For a box of your own, `Conversation` has all there is to show:
`Speaker`, `Text`, `Answers`, `Over`, and `Next()` and `Answer(index)` to go on.

## What has happened

```csharp
Story.Set("bridge_open");                 // 1
Story.Add("mushroom", 2);
if (Story.Is("mushroom >= 3 and not met_bram")) { ... }
Story.Keep("game");                       // saves it all in a slot, Story.TakeUp("game") brings it back
```

**Shown When** is a component: its object is seen and can be bumped into only while its `Condition` is true. A gate with
`not gate_open` needs no script.

A game starts with an empty story. Loading another scene keeps it; `Story.Begin()` empties it.

## Cutscenes

Give an object the component **Cutscene**, or press **Make a cutscene** in the **Timeline** tab under the scene. Every step is a bar:

| Step | What happens |
|---|---|
| Move, Scale, Turn, Fade | the object goes to a place, becomes so many times as big, turns, becomes see-through |
| Camera | the camera goes to an object or a place; `View` is how much it shows (half the height), 0 leaves it |
| Say | text at the bottom of the screen for as long as the bar is long |
| Sound, Animate | plays a sound or an animation on the object |
| Show, Hide | the object is there or not from now on |
| Remember | sets a name in the story |
| Tell | calls `Cutscene.Happened` with the text, for everything else |

- **Bars:** drag one to another moment, its right edge to another length. They stop at tenths of a second; Ctrl does not.
- **Looking at it:** drag in the ruler to see that moment in the Scene and Game tabs, or press play in the Timeline. Nothing of it stays:
  a look never gets into the saved scene or into undo.
- **Zoom** with the wheel, go along with Shift and the wheel or the middle button.
- **+ Step** begins where the selected step ends, and takes the object selected in the scene.

In the component's Properties: `Play On Start`; `Only Once`, a name in the story, so that the opening does not come again; `Can Skip`
(Escape, or a gamepad's Start, jumps to the end, and everything is then where it would have been); `Hold`, objects whose scripts stand
still meanwhile, such as the player. An object whose `Start` did not run yet is held before it: what a script hides at the start,
hide in the scene.

```csharp
await GetComponent<Cutscene>()!.Play();   // the code goes on after it
```

After the scene everything stays where the last steps put it, and `CameraFollow2D` takes the camera back.

## Languages

`Assets/Texts.csv` opens in any spreadsheet. The first column is what the game says as you wrote it, each further one a language:

| en | pl | de |
|---|---|---|
| Play | Graj | Spielen |
| {0} coins | Monety: {0} | {0} Münzen |

```bash
brls texts MyGame en pl de
```

collects what the game says: conversations, cutscenes, UI layouts, and the texts in scripts that look like something to read. It adds
what is new, keeps every translation, takes nothing out, says how many are missing, and names the translations with wrong braces or with other marks (`[b]`, `[icon=coin]`) than the text. Run it again whenever you wrote something.
Names of objects shown to the player (who can be talked to) you add yourself.

Conversations, cutscenes and all text of the [game UI](../ui/ui-system.md) are translated by themselves, at once when the language
changes. Text put together by a script asks:

```csharp
_coins.Text = Language.Text("{0} coins", 3);
Language.Current = "pl";        // kept for the next time. Without it: the language of the player's device, if the game has it
foreach (var name in Language.All) { ... Language.NameOf(name) ... }   // for a menu: "English", "Polski"
```

A text without a translation is shown as it is written. So is one whose translation has broken braces or a value the text does not have (`{1}` for
`{0} coins`); the log names it once. The table ships with every build. A game may have several, in
folders of their own; where two translate the same text, the later one by path counts. Each text element can opt out with
`Translated = false`: a player's name, for example.
