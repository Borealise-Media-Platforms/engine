# Discord

The `discord` module connects a game to Discord through the [Discord Social SDK](https://discord.com/developers/docs/discord-social-sdk/overview)
(1.11): the player's profile shows what they do (Rich Presence), friends can ask to join them or be invited, and a
player who signs in with Discord sees their Discord friends in the game. Rich Presence and invitations go through the
Discord app on the same machine and need no sign-in; without Discord they show nowhere and the game goes on.

`Borealise.Engine.Discord.Sdk` holds Discord's generated C# bindings (`Discord.g.cs`, namespace `Discord.Sdk`, from the SDK's
Unity package with UnityEngine taken out) and the native library, `discord_partner_sdk.dll` (Windows x64, 10 MB) or
`libdiscord_partner_sdk.so` (Linux x64, 14 MB). Exports take it only for games that use `DiscordPresence` (the module is
automatic). Voice, lobbies and Krisp noise suppression are left out. The SDK is under Discord's developer terms; its
licence notices ship with it (`licenses/Discord-Social-SDK-Notices.txt`).

## Setting it up

1. Create an application in the [Discord developer portal](https://discord.com/developers/applications). Its name is
   what profiles show ("Playing Borealise"). Its **Application ID** (the client id) is public, not a secret.
2. Under **Rich Presence > Art Assets**, upload the images the game names (`logo`). An image key can also be an
   `https://` URL.
3. For signing in: under **OAuth2**, turn on **Public Client** (the SDK signs in with PKCE, without a client secret) and
   add the redirect `http://127.0.0.1/callback`.
4. Put a `DiscordPresence` component on an object that lives as long as the game (`DontDestroyOnLoad`) and give it
   the application id, in the scene or from code before first use. It runs the SDK every frame.

```csharp
var discord = gameObject.AddComponent<DiscordPresence>();
discord.ApplicationId = "123456789012345678";
discord.Set(new DiscordActivity(
    Details: "In the Hub",
    State: "Listening to a track",
    Start: joinedAt,
    LargeImage: "logo", LargeText: "Borealise",
    PartySize: 12, PartyMax: 300, PartyId: "hub",
    JoinSecret: "hub"));                     // friends can join: Discord hands "hub" to their game
discord.Client!.JoinRequested += secret => TravelTo(secret);
```

`Set(null)` clears the activity; destroying the component (or quitting) clears it too. `DiscordPresence.Client` is null
without a valid id or on a platform without the SDK (browser builds), so code that uses it checks.

## Rich Presence and invitations

- **Pacing.** Discord accepts five updates in 20 seconds. `DiscordClient` sends at most one every 4 seconds and only
  when the activity changed, so a game may call `Set` every frame.
- **Joining.** An activity with a party (`PartyId`, `PartyMax`) and a `JoinSecret` gets Discord's "Ask to join" and
  invite buttons (and no link buttons). When a friend joins, their game gets the secret in `JoinRequested`. If their game
  is closed, Discord starts it with the launch command, which `DiscordPresence` registers as the running executable.
  In the editor that is the editor. The secret reaches anyone the player invites, so it names a place, never a credential.
- **Music.** `Listening: true` shows "Listening to" instead of "Playing", with the details (the track) as the status
  line in member lists; `Start` and `End` together draw a progress bar, as Spotify's activity does.
- **Limits.** Text shorter than 2 characters is left out (Discord refuses it); longer text is cut to 128 characters,
  button labels to 32.

## Signing in with Discord

```csharp
var tokens = await discord.Client!.AuthorizeAsync();   // Discord asks the player; DiscordException if declined
await discord.Client.SignInAsync(tokens.AccessToken);  // friends follow once SignedIn
// later runs: await Client.RefreshAsync(saved.RefreshToken) without asking again
IReadOnlyList<DiscordFriend> friends = discord.Client.Friends(); // in this game first, then online, by name
```

`AuthorizeAsync` asks for Discord's default presence scopes (`openid sdk.social_layer_presence`): the account, friends
and their presence, no messages or voice. The access token also proves the player's Discord account to a backend: call
`https://discord.com/api/v10/oauth2/@me` with it and check that `application.id` is the game's, since a token
of another application would carry another user's consent. Keep the refresh token like a password (it signs the player
in to Discord as this game).

## Threading and errors

Everything runs on the game thread: the SDK's callbacks run inside `DiscordClient.Update`, so `JoinRequested` and
the tasks' continuations come back there. Connection errors and refused activities are logged (`DiscordClient`, events
7001-7004); only the sign-in tasks throw, as `DiscordException` with Discord's message.
