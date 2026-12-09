# WebGL2 backend

`Borealise.Engine.Graphics.WebGL` implements `IGraphicsDevice` on WebGL2 for games that run in a browser
(.NET `browser-wasm`). It covers the 2D path: sprites, text, UI, render targets, scissor, blending and `ReadPixels`.
3D draws with joints or instances throw `NotSupportedException`.

## How a frame reaches the GPU

A call from WebAssembly into JavaScript costs more than the GL call it makes, so the device does not call WebGL
per draw. Every resource and draw call is recorded into a `WebGLStream`: little-endian Int32 words, floats as their
bits, byte data padded to whole words. `Present()` hands the whole stream to `webgl.flush` in `mnvt.js` (`web/src/webgl`),
which executes it in one call. `ReadPixels` flushes first. The browser shows the canvas when the frame's callback
returns.

Two calls go to JavaScript at once:

- `init`, which creates the context;
- `createProgram`, so that compile and link errors throw `ShaderCompilationException` where the shader is created.

Opcodes and their words are listed on `WebGLOp`. The JS executor and the C# writer must change together.

## Shaders

Engine shaders are GL-style GLSL 450 ([rendering](rendering.md)). `GlslEs.Translate` turns them into GLSL ES 3.00:

- it replaces the `#version` line with `#version 300 es` and adds default `highp` precisions;
- it removes `binding` qualifiers, because samplers are bound by name to texture units in declaration order.

Uniforms are set by name on every draw, as a uniform block would be:

- `uViewProjection` and `uModel` come from the draw;
- other uniforms come from the material;
- anything unset is zero.

Uniform arrays (`uJoints`, `uInstances`, lights) are not supported.

## Conventions

- Viewport and scissor origins are bottom-left, as on the Vulkan backend. The Vulkan backend gets there by flipping its viewport; WebGL has this natively.
- Render targets render bottom-up, as GL does, so `RenderTarget2D.IsFlippedVertically` is true here. On Vulkan it is false. `SpriteBatch` and `UIPainter` already honour it.
- Projections use Vulkan's 0..1 depth range. GL clips to -1..1, so 2D depth ordering is kept but half the depth precision is unused.

## Use

```csharp
await WebGLGraphicsDevice.ImportAsync();                    // once, before the loop starts
var device = WebGLGraphicsDevice.Create("canvas-id", width, height); // e.g. in IGameLoop.Load
```

`CreateAsync` does both.

The JS side is part of the host's one script, `mnvt.js`, served next to `index.html` ([web export](../build-system/web-export.md#the-script)).
`ImportAsync` imports it as `mnvt-webgl` from `../mnvt.js`, a path relative to `_framework/dotnet.js`. The types are marked
`[SupportedOSPlatform("browser")]`.
