# Web export

`brls build <project> --target web` (or `browser-wasm`) exports a 2D or 3D game as a static site. It runs in any browser
with WebGL 2 and WebAssembly, and any static web server can host it.

```bash
scripts\brls.cmd build samples/Platformer --target web --output Builds/web
cd Builds/web && python -m http.server 8080    # then open http://localhost:8080
```

In the editor it is **Build > Publish for the Browser**: it gets the tools, builds and packs one ZIP for itch.io or any web
space ([editor](../editor/editor.md)). The `.br` and `.gz` copies stay out of that ZIP: they are for a web server of your own.

The site must be served over https, or from `localhost`. Browsers allow Web Crypto, which checks the build's
signature, only there.

## What the build contains

```text
index.html     the page: a full-window canvas and the start screen over it
loading-logo.* the game's logo on that screen, if its loadingScreen has one
brls.<hash>.js the one script: the .NET start-up, the WebGL2 backend, the canvas window, audio, storage, signatures
_framework/    .NET for WebAssembly, the engine and the game's code, trimmed
<Game>_Data/   package.json, package.sig and the .brlspack packages
```

## The script

The script is written in TypeScript in [`web/src`](../../web/src) and bundled into `web/dist` (not in git) by
`web/bundle.mjs`, a small bundler on Babel. `Borealise.Engine.WebHost` runs it before it builds (`BrlsBundleWeb`: `npm ci`
the first time, then only when `web/src` changed) and publishes `web/dist` at the site's root. Projects have no
`wwwroot`. **Browser builds from the sources need Node.js 24 or later** (BRLB404 without it); an
installed engine carries the bundled script. Both need .NET's WebAssembly tools: `dotnet workload install wasm-tools`
(BRLB416 without them), and on Linux libatomic and Python 3 (BRLB417).

- **One file, one line.** The modules go one after another in one scope: dependencies first, types stripped, then
  minified by Babel's generator (no comments or spaces; names are kept, so a stack trace still reads). Two modules
  declaring the same top-level name fail the bundle instead of being renamed.
- **One module for three callers.** The page loads `brls.js`, which starts .NET (`main.ts`, without a top-level await:
  .NET imports the same module while the game starts, and an import waits for the module's evaluation to end). .NET
  then imports it as `brls-host`, `brls-web` and `brls-webgl` and calls one namespace each:
  `[JSImport("webgl.flush", "brls-webgl")]`.
- **Worklets and workers** are modules too: `import source from './output.worklet?source'` bundles the file on its own
  and inlines its code as a string, which the page loads from a Blob.
- **A new address per build.** The script is `brls.<hash>.js` (its content's SHA-256) and the page loads it as
  `brls.<hash>.js?built=<unix time>`, so browsers and CDNs never serve a stale one. The time stays while the script
  does. `main.ts` publishes its own address (`brlsScript`) and .NET imports exactly that (`HostScript`): another
  address would load a second copy of the module.
- **By hand**, in `web/`: `npm run build`, or `npm run build -- --pretty` for a readable bundle to debug in a browser.
  CI runs `npm run check`: types (`tsc`), the bundle, and the bundler's tests (`node --test`).

The host is `Borealise.Engine.WebHost`, a .NET WebAssembly app. It is built per game with the game's modules only, from the
same generated bootstrap as the desktop host (`ModuleBootstrap`).

- **Rendering**: [WebGL2 backend](../graphics/webgl.md).
- **Window and input**: [web platform](../engine/web-platform.md). The browser drives the frame loop with
  `requestAnimationFrame`, through `GameApplication.RunAsync` and `IGameWindow.RunAsync`.
- **Game code**: compiled into the host, as in ahead-of-time builds. The generated `GameComponents` registers the
  components, and DLC code is compiled in too (`content.dlcCode`). A browser cannot load assemblies the trimmer did
  not see, so there is no code loading and no hot reload. Obfuscation keeps type names for the same reason.
- **Audio**: Web Audio (`WebAudioOutput`: an AudioWorklet asks the mixer for blocks, which render on the page's one thread, and plays from about 170 ms queued so a long frame or a GC pause does not cut the sound; sound effects start that much late. A `ScriptProcessorNode` of 4096 frames takes over where AudioWorklet is missing, as on plain http). The browser keeps it suspended until the first touch, click or key press; on iOS the silent switch mutes it. The microphone (`WebAudioCapture`, getUserMedia with the browser's echo cancellation) records on an AudioWorklet that posts ~43 ms chunks, so a busy page delays the voice instead of cutting it; without AudioWorklet a 4096-frame `ScriptProcessorNode` records.
- **Caching**: the runtime's files carry content hashes, but `_framework/dotnet.js`, which names them, does not, and a
  CDN may keep it for hours (Cloudflare's browser TTL overrides `no-cache` on `.js`). The script asks for its ETag past
  every cache and imports `dotnet.js?build=<ETag>`; .NET passes that query on to every file it loads. A new build is
  all new addresses, an unchanged one stays cached, and an old `dotnet.js` never meets a new runtime (Mono's "runtime
  and class libraries are out of sync").
- **Content**: the page starts downloading the packages as it opens (`web/src/host/content.ts`), beside the runtime,
  and `WebContent` takes them when .NET runs. Audio with `"loadType": "streaming"` goes into a package of its own,
  `deferred.brlspack`, which the game starts without: it is downloaded once a source has wanted it for a few seconds
  with the sound on, and that source then plays (`GameContent.Deferred`, `IAssetReader.IsDeferred`).
- **Builds without SIMD**: browsers turn WebAssembly SIMD off on CPUs without SSE4.1, so the host is built with
  `WasmEnableSIMD=false`, one build for every browser. Games with 3D physics are built with it, since
  BEPUphysics is too slow without: on such a CPU they say that the browser is too old.

## The start screen

Until the game runs, the page shows its logo, a bar and a line of text, in the colours of the project's `loadingScreen`
(`WebExport.DressPage`); the tab has the project's name. The bar counts the runtime's files and the content's bytes.
`loadingScreen.webNotice` (a text by language, `"en"`, `"pl"`) stands under it. The page stays until the first scene runs
(`IGameWindow.Started`). An exported page names its runtime itself (`data-build`) and preloads its scripts. A
start that fails says why, in English or Polish by the browser's language, with a button that loads the page again.

## The game's own site files

Files in the project's `Web/` folder (a `404.html`, `robots.txt`, icons) are copied to the site's root beside the
host's, folders kept. They cannot replace the host's files (`index.html`, the script, `_framework/`): the build fails
with BRLB523. The web server decides what they do, as with any static site (`error_page 404 /404.html;` in nginx).

## Content and trust

The host downloads `<Game>_Data/` into the in-memory file system, and the engine reads it from there as from a disk.

- **Signature.** .NET in the browser has no ECDSA, so the browser checks the manifest's signature with Web Crypto.
  The key is the one compiled into the host.
- **Packages.** The manifest pins each package's header hash, and the header covers every chunk's hash. So the
  packages are verified through the manifest, as on the desktop.
- **No encryption.** Packages are never encrypted for the browser. .NET there has no AES-GCM, and the key would ship
  in the page for anyone to read. The build turns `encrypt` off for this target.

## Limits

Modules a browser cannot run fail the build with `BRLB125`:

- `terrain`: terrain worlds are not made for a browser yet. Other 3D games run, on WebGL 2.
- `browser*`: the embedded browser (CEF) is native code.
- `devtools`: ImGui is native code. Debug builds leave it out for this target.

`networking` works: browsers have no UDP, so `GalaxyClient.Connect(host, port)` connects over WebSocket instead
(`wss://host:port/`, `ws://` for this machine). The server listens for it with `GameServerOptions.WebSocketPort`
(plain ws; put a TLS proxy in front of it for wss). Galaxy's encryption runs in the browser on BouncyCastle's managed
P-256, HKDF and AES-GCM, so the protocol is the same as over UDP.

The validator also checks the site:

- `BRLB521`: a required file is missing.
- `BRLB522`: `_framework` holds desktop-only or native engine code, such as Vulkan, DebugUI, CEF or OpenAL.

`--run` does not run browser builds (`BRLB126`).

Other limits:

- **3D.** It looks as on a computer, shadows included, but the processor does more: C# is interpreted, animated models are moved by
  the processor, and copies are drawn one by one. The template `island-3d` (60 to 70 objects in view, three guards) needs about 11 ms a frame
  for drawing and 6 ms for each step of the game on a Xeon E-2288G, without the graphics card's part. Keep the number of
  objects small, and try the game on the computers it is meant for.
- **Memory.** The packages live in memory twice: as downloads, and in the in-memory file system.
- **Threads.** The game runs on one thread, the page's. Code that blocks on another thread, or starts one, fails.
- **Input.** There is no IME text composition. On touch screens a tap on the canvas opens the phone keyboard while a game UI text field is focused (`InputState.TextEntry`, a hidden `<input>` focused from the tap); keys that arrive without a `code` (soft keyboards) match by `key`.
