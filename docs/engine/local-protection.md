# Local data protection

`Borealise.Engine.Security.LocalProtection` (core module, always shipped) keeps small secrets a game stores on the player's
machine, such as a session token or a remembered sign-in, unreadable outside this account on this computer: a copied
file, another user or another machine gets nothing. On Windows it is DPAPI for the current user. On Linux it is
AES-GCM with a random key in `~/.local/share/Borealise.Engine/local-protection.key` (`KeyFileProtection`), created 0600 in a
0700 folder, with a subkey per purpose: another account cannot read the key, and a copied data file is useless
without it. On Android it is the same key file in the app's private storage, which no other app can read (the APK
turns backups off, so the key does not leave the phone).

```csharp
using Borealise.Engine.Security;

string stored = LocalProtection.ProtectString(token, "MyGame.SessionTokens");
string? token = LocalProtection.UnprotectString(stored, "MyGame.SessionTokens"); // null: sign in again
```

- **Purpose.** Each purpose mixes in its own entropy, so data protected for one purpose does not unprotect for another.
  Keep it constant for the data's lifetime.
- **Unreadable is missing.** `Unprotect`/`UnprotectString` return null for damaged data, another user's or machine's,
  another purpose, or text that was never protected; treat it as "not signed in", never crash on it.
- **Elsewhere** (macOS, the browser) `IsAvailable` is false and `Protect` throws `PlatformNotSupportedException`;
  decide what to do without it (keep nothing and ask again) instead of writing the secret in the clear.
- **Linux key.** Deleting or replacing the key file makes everything protected with it unreadable (treated as missing).
- It protects data at rest against other accounts and copies, not against code running as the same user.
- Not for game content (that is the [virtual file system](../architecture/virtual-filesystem.md)) or large files.

Tests: `Security.Tests` (`LocalProtectionTests`, `KeyFileProtectionTests`, also run on Linux); architecture rule `Security_HasNoEngineDependencies_AndOnlyDpapi`.
