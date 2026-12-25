# {{Name}}

A finished game for up to eight: collect coins, ram the others and theirs fall out. Whoever has the most after a minute wins.
W A S D or the arrows move, Space rams while you move; on a gamepad the left stick and A.

## Play it with others

```bash
brls build . --target web --configuration release --output Web
brls host Web
```

It prints an address. Open it: the page's address now ends in `?room=...`. Send that to friends in your network, and they are in the
same yard. For friends elsewhere run `brls host` on a computer the internet reaches.

To try it alone, open the address in two windows. Without a server the game works too, for one.

## Change something first

1. **The rules.** Choose `Game` in the editor: seconds in a round, how many coins.
2. **How it feels.** Open `Assets/Prefabs/Racer`: `Speed`, `Ram Speed`, `Coins Lost`.
3. **Something else to share.** In `Scripts/Racer.cs` `Points` has `[Shared]` in front of it, so everybody sees it. Give another
   field the same.

## Where things are

| Script | What is in it |
|---|---|
| `Scripts/Game.cs` | rounds and coins: what the host decides |
| `Scripts/Racer.cs` | moving, ramming, collecting: what each player's own computer does |
| `Scripts/Screens.cs` | the time, the points, the address for friends |
| `Scripts/Controls.cs` | every key and gamepad button |

Nobody checks what a player's computer says about its own racer, so somebody can cheat. Among friends that is fine.
Pictures and sounds were made for this template and are yours to use, like the rest of it (MIT licence).
