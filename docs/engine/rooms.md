# Playing together

A game for several needs three things: a place to meet, objects that are the same for everybody, and values that are. `Room` has them,
and no server of your own to write. `brls new Yard --template together-2d` is a finished game made this way.

## In a minute

1. Put a **Shared Object** on the player's prefab and take the tick from `Can Be Taken`.
2. Put **Room Players** on an object in the scene and choose that prefab. `Places` are the spots where players appear.
3. Build for the web and host it:

```bash
brls build . --target web --configuration release --output Web
brls host Web
```

It prints an address. Whoever opens it gets a room, and the browser's address line then ends in `?room=8ZQYXE`: that address is the
invitation. Two windows on one computer are enough to try it.

Without a server the same game works for one. `Room.Problem` says why nobody else is there.

## Who moves what

Every shared object has an owner, and only the owner's computer moves it. The others see it a tenth of a second later (`Smoothing`),
and smoothly.

| Object | Belongs to |
|---|---|
| Made with `Room.Spawn(prefab, place)` | who made it |
| Stands in the scene and has a Shared Object | the host: the player who is there longest |
| Taken with `shared.Take()` | who took it last, if `Can Be Taken` is on |

The scripts beside a Shared Object run only on its owner's computer, so the keys move your character and not everybody's. Physics lets
go of it on the others' too. Turn `Scripts Only For Owner` off when a script must run everywhere, and ask `IsMine` in it. Scripts on
objects below it always run everywhere: a good place for a name or a color.

When a player leaves, their objects go. Things of the scene, and those with `Stays When Owner Leaves`, go to the next host.

`Prefab.Instantiate` still makes an object only here, which is right for sparks and wrong for a bullet that should hit somebody else.

## Fields

```csharp
public sealed class Fighter : Component
{
    [Shared(nameof(HealthChanged))] public int Health = 3;

    private void HealthChanged() { /* on the others' computers, when it arrives */ }
}
```

The owner changes the field, everybody gets it. Numbers, text, vectors, colors and lists of them work, up to 8,000 letters as JSON.

## Values, messages, one winner

```csharp
Room.Set("round", 2);                         // for everybody, and for those who come later
var round = Room.Get("round", 0);

Room.Tell("hit", direction, other.Owner);     // once, to one player; without the last word to all others
Room.On<Vector2>(this, "hit", (from, direction) => Push(direction));

if (await coin.Remove()) { Points++; }        // two touch it at once: only one gets true
```

What nobody owns, such as the clock or the next wave, one computer decides: `if (Room.IsHost)`. Keep it in `Room.Set` and not in a
field, and the next host goes on from there when this one leaves.

Two who set the same value at the same moment: the later one stays, and it is the same for all. So `Room.Set("score", score + 1)` from
two computers may count once. Let each player count their own, or `Tell` the host.

`Room.Join("NAME")`, `Room.Leave()`, `Room.Players`, `Room.PlayerJoined`, `Room.PlayerLeft` and `Room.Lost` are there for a lobby of
your own. A room's name is letters and digits; upper and lower case are the same.

## The server

`brls host [folder] [--port 7777] [--players 16]` passes on what players send. It knows nothing of the game, so one server is enough for
several. A room exists as long as somebody is in it.

- **In the browser** the rooms are where the page came from. Put the page elsewhere and say where they are in `Server`.
- **Desktop games** connect by UDP to `Server`, `example.com` or `example.com:7777`; empty is this computer. They meet players from the
  browser in the same rooms.
- **On the internet** the server needs a computer that others reach, with the port open for TCP and UDP. A page with `https` needs `https`
  for the rooms too: put a web server that passes WebSockets on (Caddy, nginx) in front, and use `https://example.com/` as `Server`.
- Static hosting such as itch.io or GitHub Pages has no rooms. The game plays for one there unless `Server` names a server.

## What it does not do

- **It does not stop cheating.** Nobody checks what a computer says about its own objects. Among friends that is fine; for a game with
  prizes write the server yourself ([networking](../architecture/networking.md)).
- Everybody is thought to be in the same scene. Change it for all at once, for example when a value of the room changes.
- A shared object's children are not told of: only its own place, turn, size and fields.
- About 150 objects moving at the same time per player. Things that stand still cost nothing.
