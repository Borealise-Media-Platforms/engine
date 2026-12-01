# Discord Rich Presence

The `discord` module shows what the player is doing on their Discord profile: a game's name and art, two lines of
text, the time elapsed, a party size and up to two link buttons. It talks to the Discord client running on the same
machine over Discord's local IPC, so it needs no native library, no account linking and no network access. Without
Discord, or with Discord closed, it does nothing and costs nothing; when Discord starts later, it connects.

## Setting it up

1. Create an application in the [Discord developer portal](https://discord.com/developers/applications). Its name is
   what profiles show ("Playing Borealise"). Its **Application ID** (the client id) is public, not a secret.
2. Under **Rich Presence > Art Assets**, upload the images the game names (`logo`, `music`). An image key can also be an
   `https://` URL.
3. Add a `DiscordPresence` component, with the application id, to an object that lives as long as the game
   (`DontDestroyOnLoad`), or add it from code.
4. Call `Set` whenever the game's state changes:

```csharp
var presence = gameObject.AddComponent<DiscordPresence>();
presence.ApplicationId = "123456789012345678"; // before the component wakes, or set it in the scene
presence.Set(new DiscordActivity(
    Details: "In the Hub",
    State: "Listening to a track",
    Start: joinedAt,
    LargeImage: "logo", LargeText: "Borealise",
    PartySize: 12, PartyMax: 300));
```

`Set(null)` clears the activity; destroying the component (or quitting) clears it too.

## How it behaves

- **Pacing.** Discord accepts five updates in 20 seconds. The component sends at most one every 4 seconds and always
  the latest, so a game may call `Set` every frame: unchanged activities are not sent again.
- **Connection.** A background task tries the pipes `discord-ipc-0` to `-9` (Windows) or the Unix sockets of those names
  in `XDG_RUNTIME_DIR`, `TMPDIR`, `TMP`, `TEMP` or `/tmp`, including the Flatpak and Snap subdirectories (Linux, macOS).
  It tries again every 20 seconds while Discord is not there, and resends the activity after Discord restarts.
- **Limits.** Text shorter than 2 characters is left out (Discord refuses it); longer text is cut to 128 characters,
  button labels to 32. Only the first two buttons are sent; the player does not see their own buttons.
- **Errors.** A refused handshake (a wrong application id) and rejected activities are logged as warnings
  (`DiscordRichPresence`, events 7002 and 7003); connection losses at debug level. The game never sees an exception.

`DiscordRichPresence` (namespace `MNVTEngine.Discord`) is the same client without a component, for tools and hosts
that have no scene.

## Not covered

The module sets the activity only. Join and spectate invitations, lobbies, voice and the Discord Social SDK's account
features are not part of it: they need Discord's native SDK and the application's approval.
