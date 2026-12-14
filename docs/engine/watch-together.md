# Watch together

A room whose mode is `cinema` watches one video together, in the world on a screen the game draws (`VideoSurface` is a
texture sprites and materials sample). The room is the authority over the session; every player fetches and decodes the
media itself, so **no frame ever crosses the wire**.

## The three pieces

| Assembly | Module | What it holds |
|---|---|---|
| `Borealise.Engine.WatchTogether` | `watch` | `WatchSession` (the authority: permissions, revision, clock), `PlaybackSynchronizer` (drift → nothing, a rate change, or a seek), `WatchMedia` (source validation), `IMediaBackend` — the interfaces a platform's decoder implements. Referenced by the game room. |
| `Borealise.Engine.WatchTogether.Rendering` | `watch` | `VideoSurface`: a decoded frame is copied on the decoder's thread and uploaded on the graphics thread into a runtime texture published as `asset:<id>`. Remade only when the video's size changes. |
| `Borealise.Engine.WatchTogether.FFmpeg` | `watch.ffmpeg` | The desktop decoder: FFmpeg demuxes and decodes; frames are presented on their presentation timestamps, and the sound is resampled to 48 kHz stereo 16-bit for a streaming voice. |

## The session

`WatchSession` publishes one `WatchState` (media, position, playing, rate, revision, host, owner) and validates every
command: the actor must be the host, a moderator, or (by policy) the media's owner; the revision must be the one the
player saw, so two players acting at once cannot both win; seeks stay inside the media and the rate stays 0.25–4×.
Ending (skip, stop, played out) clears it. When the owner leaves, the host holds control: the session never waits for
someone who is gone. The room wires this in `Borealise.GameRoom/Watch` (see the game repository's
`Documentation/NETWORKING.md` for the messages).

A client compares its position to the room's `PlaybackSynchronizer` thresholds: nothing to 150 ms, one rate step to
500 ms, two to 2 s, and a seek beyond that.

## FFmpeg on the desktops

The native libraries are **not in the repository** (about 130 MB per platform). `scripts/Fetch-FFmpeg.ps1` downloads
BtbN's LGPL shared build (FFmpeg 8.1: `avformat`, `avcodec`, `avutil`, `swscale`, `swresample`) for win-x64 and linux-x64 into the
folder the game ships them in (every library the build the bindings know: one missing makes every call fail):

```powershell
scripts/Fetch-FFmpeg.ps1 -Target Dependencies/Native/FFmpeg
```

`FfmpegMediaBackend` looks for them in `Dependencies/Native/FFmpeg` beside the game (or `BOREALISE_FFMPEG` for tests and
tools); without them `CanPlay` is false and nothing tries to open a media. A desktop export with `watch.ffmpeg` copies
the target's folder from the engine's `Dependencies/Native/FFmpeg/<target>` (or `BRLS_FFMPEG_LIBS/<target>`, for a build
machine that keeps them outside the tree) into the game; a warning says so when they are missing. The folder is
git-ignored in the engine tree, so a checkout that keeps it keeps it across clean builds. The licence is LGPL: `LICENSE.txt` travels with the libraries; list FFmpeg under third-party notices.

The module's managed backend ships on every platform (it is portable); only its libraries are desktop-only, so Android
and the browser builds have the module and no decoder yet — they show what plays without a picture until MediaCodec and
the browser's `<video>` adapters land.

## Limits today

- Software decoding; no hardware acceleration.
- The sound plays at 1×: with another rate it is silent (the picture keeps the pace).
- A rate change re-paces from the next frame, not from the moment it changed (a seek resets the pace).
- The browser and Android backends are not written yet (`watch.ffmpeg` ships there without libraries, showing the state only).
