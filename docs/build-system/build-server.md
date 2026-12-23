# Build server

`src/Tooling/Borealise.Engine.BuildServer` (`brls-build-server`) builds a game on a machine of its own when its GitHub
repository, or the engine's, changes. It checks out the engine and the game side by side, runs the engine's
`brls build` for the profiles a trigger names, keeps each build with its log and packages, and runs the game's own
script after each profile (deploying, publishing). Builds run one at a time; the game's `Library` build cache stays
between them, so a build redoes only what changed.

## Flow

1. GitHub sends a push to `POST /webhook/github` (content type `application/json`, the webhook secret, event
   *push*). Add the webhook to the game's repository and to the engine's.
2. A push to the game builds that ref and commit with the first trigger whose `ref` matches. A push to the engine's
   branch builds the game's branch at its head. Other refs and repositories are ignored.
3. A newer push of a branch supersedes its older build: skipped while it waits, stopped (its processes killed) while
   it runs, so the newest commit is built at once. Tags never are.
4. The build checks out the engine's branch and the game's commit under `<workspace>/src`, builds the engine's CLI
   once into `<workspace>/cli`, then for each profile runs `dotnet <workspace>/cli/brls.dll build <game>/<project>
   --profile <name> --output ...` (with `--obfuscate` and `--signing-key` when the profile asks), zips the output
   (smallest size: every player downloads it, and the embedded browser alone shrinks by some 60 MB more than with the
   fastest) to `<workspace>/builds/<id>/<profile>.zip` and runs
   the profile's hook.
   The builds version the engine from its commit alone (`BRLS_REPRODUCIBLE=true`, `SOURCE_DATE_EPOCH` the engine
   commit's time, `BRLS_BUILD_NUMBER=1`), so its assemblies stay identical, and are not compiled again, until the
   engine changes; the game's script builds share one output folder per configuration for the same reason. Set
   `BRLS_CHANNEL` in the server's environment for the channel (`release`, not the `development` default).
5. With a GitHub token, the commit gets a status (`brls-build/<trigger>`): pending, then success or failure, linked
   to the build.

The hook is a shell command (`bash -c`, `cmd /c` on Windows) run in the game's checkout with these variables, on top
of the server's environment and the profile's `environment`:

| Variable | Value |
|---|---|
| `BRLS_BUILD_ID`, `BRLS_BUILD_REF`, `BRLS_BUILD_COMMIT` | the build, the ref and the game commit built |
| `BRLS_BUILD_PROFILE` | the profile |
| `BRLS_BUILD_OUTPUT` | the game as built (deleted after the hook) |
| `BRLS_BUILD_PACKAGE` | its zip |
| `BRLS_BUILD_REPORT` | the build report (JSON) |
| `BRLS_BUILD_VERSION` | the game's version (`engine.fileVersion` of the report) |

A failed build or hook fails its profile and the build; the other profiles still run.

## Configuration

`appsettings.json`, section `BuildServer`, or the environment (`BuildServer__WebhookSecret`, ...):

```json
{
  "BuildServer": {
    "Workspace": "/srv/brls-build",
    "PublicUrl": "https://build.example.com/",
    "KeepBuilds": 30,
    "ProfileTimeout": "01:00:00",
    "Engine": { "Url": "https://github.com/Borealise-Media-Platforms/engine.git", "Branch": "main", "Folder": "engine" },
    "Game": { "Url": "https://github.com/studio/Game.git", "Branch": "master", "Folder": "Game" },
    "Project": "Client",
    "Triggers": [
      { "Name": "staging", "Ref": "refs/heads/master",
        "Profiles": [ { "Profile": "web", "Hook": "Deploy/builder/deploy-web.sh" } ] },
      { "Name": "release", "Ref": "refs/tags/v*",
        "Profiles": [ { "Profile": "release", "Obfuscate": true, "ObfuscationScheme": "unicode",
                        "SigningKey": "/etc/brls-build/release-signing.pem" } ] }
    ]
  }
}
```

Secrets go in the environment, never in a repository:

- `BuildServer__WebhookSecret`: the webhooks' secret. Without it every delivery is refused.
- `BuildServer__AdminKey`: the API's bearer key. Without it the API is off.
- `BuildServer__GitHubToken`: clones private repositories and sets commit statuses (fine-grained token: contents
  read, commit statuses read and write).
  A private repository can be cloned with a read-only deploy key instead: give it as `git@github.com:owner/name.git`
  and put the key in the server user's `~/.ssh` (with a `Host github.com` entry naming it).
- Whatever the builds need, which they inherit: `SENTRY_AUTH_TOKEN` ([Sentry](../engine/crash-reporting.md#sentry)),
  `BRLS_OBFUSCATION_SEED`, the hooks' keys.

## API

`GET /health` is open. The rest needs `Authorization: Bearer <admin key>`:

| Request | Answer |
|---|---|
| `GET /builds` | the builds, newest first |
| `GET /builds/{id}` | one build: state, commits, each profile's state, version, package and duration |
| `GET /builds/{id}/log` | its log |
| `GET /builds/{id}/packages/{profile}.zip` | a profile's package |
| `POST /builds?ref=master` | starts a build of a branch or tag (a name or a full ref) |

The server listens on `http://127.0.0.1:5090` by default: put a reverse proxy with TLS in front of it for GitHub.

## Machine

A Linux machine with the .NET SDK of `global.json`, git, the `wasm-tools` workload and Node.js 24 for browser profiles, and a JDK
with the Android SDK for Android profiles ([Android export](android-export.md)). Windows profiles build on Linux too
(`win-x64` is a cross build); ahead-of-time profiles build only for the system they run on.

## Limitations

- One build at a time, on one machine; there are no agents.
- Builds that were running when the server stopped are marked interrupted and not retried.
- The packages are served to the API only; publishing them is the hooks' job.
