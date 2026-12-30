# Android export

`brls build <project> --target android` (or `"target": "android"` in a profile) exports a game as one APK. The APK
runs on 32- and 64-bit ARM phones (many phones with Android 8 to 10 run a 32-bit system) and on x86_64 emulators with Android 8 (API 26) or later: with Vulkan 1.3 where the phone has it, otherwise with OpenGL ES 3.0 (as the desktop's OpenGL fallback; [rendering](../graphics/rendering.md)).

```bash
scripts\brls.cmd build samples/Platformer --target android --output Builds/android
```

## Trying a game on a phone

**Build > Run on a Phone** in the editor lists the phones that are connected, puts the project on the chosen one, starts it and shows its log in the
Console until it ends. The phone used last gets an entry of its own in the menu. The same in a terminal:

```bash
brls android devices
brls android run MyGame                   # --device <serial> for one of several; Ctrl+C ends the game
brls android pair 192.168.1.20:37123 123456   # over Wi-Fi, Android 11 and later: what "Pair device with pairing code" shows
brls android connect 192.168.1.20:40001       # then the address of the "Wireless debugging" screen itself
```

The phone needs **USB debugging**: tap Settings > About phone > Build number seven times, then turn it on in Developer options, connect the cable and allow
this computer when the phone asks.

- The first run builds an app, which takes minutes. After that only the game's packages are built and sent, so a changed script or scene is on the
  phone in seconds. A new app is made when the engine, the modules, the app's id, permissions, icon, orientation, version or the phone's
  processor change (`AndroidTrial.Stamp`).
- The app is one of its own beside the released game: its id ends with `.trial` and its name with "(trial)", so the game from the store and its saves stay as
  they are. It is built for the processor of that phone only.
- It is signed with this computer's test key and is `debuggable`, which is what lets adb put the packages into its folder (`files/trial`). Their signature
  is checked as in any export. The code that looks there is behind `BRLS_TRIAL` and is not in a build that is given away.
- A phone that has the trial from another computer refuses it. The editor asks before it removes that one, for its saves go too (`--remove` in `brls`).
- When the cable comes out, the game goes on at the phone; the next run sends what is missing.
- It is made in `Builds/phone` (`AndroidDebugBridge`, `AndroidTrialRun`, `AndroidRunner`).

## Toolchain

Beside the .NET SDK a build needs .NET's `android` workload, Google's Android SDK and a JDK (17 to 21; a newer `JAVA_HOME` is left alone), about 4 GB together. One command gets
what is missing, into `Android/Sdk` and `Android/jdk` of your local application data (`~/.local/share` on Linux):

```bash
brls tools android                      # says what is missing
brls tools android --accept-licenses    # gets it; you agree to Google's licences with that
```

- `ANDROID_HOME` and `JAVA_HOME` name others that are there already.
- Without them a build stops at once with `BRLB418`.
- A .NET that belongs to the system (a Linux package) takes a workload only from root; the command then says what to run.
- It works with the engine's sources and with an installed engine, which has the host's startup project in `Engine/GameHost.Android` and builds it from its packages.

- A Linux build machine needs glibc 2.33 or newer: the SDK's zip tool (`libZipSharpNative`) does not load on older
  ones (`XAJVC7000`).

The host is not compiled ReadyToRun (`PublishReadyToRun` is off): the SDK's assembly pipeline cannot rewrite
precompiled assemblies (`XALNS7015`), so the app's C# starts on the JIT.

Every build starts with an empty `artifacts-android` folder: a kept one let the SDK's Java-callable-wrapper pass go
stale after an engine change, and the APK came out without its JNI marshal methods — the game then died at `onCreate`
(`UnsatisfiedLinkError`) instead of starting.

A build takes several minutes. The APK carries the game's version: the one in **Edit > Project Settings** (`version` in the project file), or the
scripts assembly's when there is none (`0.1.886` is version code 100886). Give every update a higher one, so Android installs a newer build over an older one. New projects start with 0.1.0. A build with the game's own
key remembers its version beside the key; one that is lower (or, for Google Play, the same) gets the warning `BRLB138` with the next free version.

### Signing

Without a key of its own a game has the SDK's debug signature: fine to try, not to release, and every build says so (`BRLB133`). **Build Settings > Android > Create Key** makes one, and so does

```bash
brls tools android-key MyGame
```

The key (`game.keystore`) and its password (`password.txt`) go into a folder of yours outside the project, `Borealise.Engine/Keys/AndroidKeys/<app id>` in the
local application data. Builds on this computer use it by themselves; copied to the same place on another computer it works there too. **Keep a copy in a safe
place.** A game that is already out signed with another key goes on with that one: phones refuse the update otherwise.

A build server gives the key in its environment, which goes before the folder (`AndroidSigning`; a half-set one fails with `BRLB131`, errors of the signing
tools are `BRLB132`):

| Variable | |
|---|---|
| `BRLS_ANDROID_KEYSTORE`, `BRLS_ANDROID_KEYSTORE_PASSWORD` | the keystore with the game's key |
| `BRLS_ANDROID_OLD_KEYSTORE`, `BRLS_ANDROID_LINEAGE` | the key players' installs have and the file in which it hands over to the new one, for a game already out with another key. Its password is `BRLS_ANDROID_OLD_KEYSTORE_PASSWORD`, or the debug keystore's |

Android refuses an update signed with another key, so keep the keystore and its password backed up: losing them means
every player installs again. `apksigner rotate --out lineage --old-signer --ks old --new-signer --ks new` makes a lineage.
Android 13 and later then know the app by the new key, older versions by the old one.

### Google Play

Google Play takes app bundles only. **For Google Play** in Build Settings (`"googlePlay": true` in the project's `"android"` section) makes `<Game>.aab` beside the
APK, signed with the same key; Play calls it the upload key. The APK is still the one to try on a phone. A bundle with the debug signature is made with the
warning `BRLB133`, for Play refuses it. A game without a version gets no bundle (`BRLB137`). A library that phones with memory pages of 16 KB cannot load is an
error too (`BRLB139`; without a bundle, a warning).

## What the APK contains

The host is `Borealise.Engine.GameHost.Android`, a .NET for Android app. It runs on the Mono runtime of .NET for Android, with a JIT, so the game's C# loads from its
signed packages at run time, the same way as on the desktop (`jit` scripting backend only, `BRLB129` for `aot`). Like
the desktop host, it references only the game's modules (`ModuleBootstrap`).

- `<Game>_Data` (package.json, package.sig, the packages) goes into the APK's assets. On the first start, and after an
  update changes package.json, the host copies the folder to the app's files directory and loads it from there
  (`GameData`).
- The copy is made on the game's thread, so the first start does not block Android's. The process ends with the activity:
  the game's statics would outlive it otherwise.
- `GameActivity` is a full-screen activity (held as `android.orientation` says) holding one `GameView` (a `SurfaceView`). The game runs on its own
  thread (`GameThread`) inside a `HostedWindow`. The activity gives that thread the `ANativeWindow` whenever Android
  creates one, and takes it away when Android destroys it.
- Rendering is the Vulkan backend on `VK_KHR_android_surface` (`NativeWindowSurface`). In the background, the game
  thread calls `VulkanGraphicsDevice.ReleaseSurface` and pauses. On return it draws to the new window.
- A game that sets `Application.RunInBackground` (music, voice, a network session) does not pause: off the screen it
  updates 20 times a second with a framebuffer of no area, as a minimized desktop window, so nothing renders. The
  host then runs `BackgroundService`, a media-playback foreground service with a "running in the background"
  notification, because Android freezes the process of an app with nothing on the screen. It starts as the activity
  pauses (still visible, or the microphone would be refused) and ends when it resumes. Where the player allowed the microphone, the service has its type too, or Android
  11 and later would silence it. The swapchain
  uses the identity transform and the compositor rotates the image (`VulkanSwapchain.RotatedByCompositor`).
- **Permissions** follow the game's code (`AndroidPermissions`): the microphone when it calls `IAudioDevice.Capture`, the background service
  and, on Android 13 and later, notifications when it sets `Application.RunInBackground`. They are asked for at the first start. A game that
  does neither has only `INTERNET` and asks for nothing. Code that reaches these members only through reflection is not seen.
- Audio is OpenAL Soft 1.23.1 with OpenSL ES output. `Native/armeabi-v7a`, `Native/arm64-v8a` and `Native/x86_64` hold the libraries, built for Android 8 (API 26)
  with the NDK, because Silk.NET's native package has no Android build. Its Linux libraries do resolve for Android's
  runtime id, and a glibc `libopenal.so` cannot load on a phone, so the host project excludes the package's native
  assets on Android:

  ```bash
  cmake -S openal-soft-1.23.1 -B build -G "Unix Makefiles" -DCMAKE_MAKE_PROGRAM=%NDK%\prebuilt\windows-x86_64\bin\make.exe ^
    -DCMAKE_TOOLCHAIN_FILE=%NDK%\build\cmake\android.toolchain.cmake -DANDROID_ABI=arm64-v8a -DANDROID_PLATFORM=android-26 ^
    -DCMAKE_POLICY_VERSION_MINIMUM=3.5 -DALSOFT_REQUIRE_OPENSL=ON -DLIBTYPE=SHARED -DALSOFT_UTILS=OFF -DALSOFT_EXAMPLES=OFF ^
    -DALSOFT_TESTS=OFF -DALSOFT_INSTALL=OFF -DCMAKE_BUILD_TYPE=Release
  cmake --build build && llvm-strip build/libopenal.so
  ```

- The window is in density-independent pixels (screen pixels / `DisplayMetrics.Density`, about 900 x 410 on a phone in
  landscape) and the framebuffer in screen pixels, as on a HiDPI desktop: the UI sizes for the eye, and touch
  positions are in the same units. A game whose UI fits a desktop width (`UIContext.ReferenceWidth`) picks a smaller
  reference on Android.
- The launcher icon is the project's `window.icon` (the engine's without one): an adaptive icon with the image in the part
  every phone's shape shows, over the colour of its corner, plus its outline for themed icons and the notification.
- Logs go to logcat under the `Borealise.Engine` tag, and to the `Logs` folder in the app's files directory.

## The app's id and how the phone is held

```json
// MyGame.brlsproj
"android": { "applicationId": "com.mystudio.mygame", "orientation": "portrait" }
```

- `applicationId` is the app's name for Android. An update must have the same one, and two games with one id replace each other on a phone, so
  choose it before the first release. Without it the id is `com.brlsengine.<name>`.
- `orientation` is `landscape`, `portrait` or `any`. Without it games are held on the side and [apps](../engine/apps.md) every way.
- Both are in the editor's Build Settings.

## Input

- Every finger is in `Input.Touches`; the first one is the mouse as well: the left button, at its position. [Touch controls](../engine/input.md#touch) put a stick and buttons on the screen.
- Input goes to the game through `HostInputEvents`: one press of a key a frame and text apart from keys, in the order they
  came, and a tap's press and release in two frames, so nothing is lost at a low frame rate.
- Keys from a hardware keyboard, or the emulator's, map to `Key`. Back is Escape.
- While a UI text field has focus (`InputState.TextEntry`), the on-screen keyboard is shown. Its text arrives as typed
  text. Its delete arrives as Backspace and its action key as Enter. A word the keyboard is still changing (suggestions,
  swiping, accents) is typed as it changes (`TextComposition`). A password field asks for a password keyboard.
- The keyboard covers the bottom of the screen: the picture moves up until the focused field
  (`InputState.TextEntryBounds`) shows above it. A tap brings back a keyboard the player put away.

## Not available

- Modules with native code that has no Android build: `browser`, `browser.audio`, `browser.2d`, `browser.3d` and
  `devtools` (`BRLB128`).
- Running the build (`brls build --run`): install the APK with `adb` (`BRLB130`).
- The Discord SDK has no Android library: Discord presence turns itself off.
