# Materials, 3D Lighting and 2D Lighting

## Materials (`.brlsmat`, schema 2)

Materials serve sprites, tilemaps and 3D meshes. Create one from the Project panel (right-click the file list, then
**Create > Material**) and edit it in the [material inspector](../editor/editor.md#material-inspector).

```json
{
  "schemaVersion": 2,
  "shader": "builtin:standard",
  "blend": "Opaque",
  "cull": "Back",
  "renderQueue": 2000,
  "properties": {
    "_BaseColor": [1.0, 0.77, 0.34, 1.0],
    "_BaseColorMap": "asset:0f5e0000-0000-4000-8000-000000000071",
    "_Metallic": 1.0,
    "_Roughness": 0.3
  }
}
```

| Field | Meaning |
|---|---|
| `shader` | Which shader to use. Built-in: `builtin:standard` (3D PBR), `builtin:unlit` (3D) or `builtin:sprite` (2D, the default). Custom: a fragment-shader asset (`.frag`, `.glsl`) as `"asset:<guid>"`. |
| `vertexShader` | Optional, with a custom shader. A vertex-shader asset; meshes need one that reads the [mesh vertex layout](meshes.md). Without one, the built-in sprite vertex stage is used. |
| `blend` | `Opaque`, `Alpha`, `Premultiplied`, `Additive`, `Multiply`. Default: `Opaque` for the 3D shaders, `Alpha` otherwise. |
| `cull` | `Back`, `Front` or `None`. Default: `Back` for 3D shaders, `None` for 2D. |
| `depthTest`, `depthWrite` | Booleans. Default: test on; write off for transparent materials. |
| `renderQueue` | Draw order, 0–5000. 2000 is opaque; 2450 is cutout (the default when `_AlphaCutoff` > 0); 3000 and above is transparent. The default is 3000 when blending, 2000 otherwise. |
| `properties` | Values by GLSL name. Each is a number, an array of 2 or 4 numbers (colors are 4), or a texture `"asset:<guid>"`. The names `uViewProjection`, `uTexture`, `uTime`, `uModel` and `uNormalMatrix` are reserved. |

Schema 1 files, which named properties `uniforms`, load and are migrated; saving writes schema 2.

**Standard and Unlit properties** follow glTF 2.0 metallic-roughness:

| Property | Kind | Default |
|---|---|---|
| `_BaseColor`, `_BaseColorMap` | color, texture | white, white |
| `_Metallic`, `_Roughness` | 0–1 | 0, 0.5 |
| `_MetallicRoughnessMap` | texture: G = roughness, B = metallic | white |
| `_NormalMap`, `_NormalScale` | tangent-space texture, number | flat normal, 1 |
| `_OcclusionMap`, `_OcclusionStrength` | texture (R channel), 0–1 | white, 1 |
| `_EmissiveColor`, `_EmissiveMap` | HDR color, texture | black, white |
| `_AlphaCutoff` | 0–1; lower alpha is discarded | 0 (off) |

- **Unlit** uses `_BaseColor`, `_BaseColorMap` and `_AlphaCutoff`.
- **Lighting.** Standard is lit by the scene's [3D lights](#3d-lighting). In a scene without lights it shows base color × occlusion + emission, as before lighting existed.
- **Defaults.** Every slot a material leaves empty gets its default: a 1×1 white, black or flat-normal texture, or the default number.

**Textures and samplers.** A shader can declare any number of `sampler2D`s. Textures are bound by name: `uTexture` is the
draw's texture (the sprite, or the mesh renderer's), and every other sampler comes from the material. The engine
assigns every binding itself when it links a shader (`uTexture` 0, the uniform blocks 1 and 2, then the samplers in
declaration order), so explicit `layout(binding = ...)` on other samplers is replaced, and two can never collide.

**Custom shaders.** A custom shader is the **fragment stage** for the built-in sprite vertex shader:

- It receives `vTexCoord`, `vColor` and `uTexture`.
- It may declare `uniform float uTime`, which the renderer sets to seconds since start.

```glsl
#version 450 core
in vec2 vTexCoord;
in vec4 vColor;
layout(binding = 0) uniform sampler2D uTexture;
uniform float uTime;
uniform vec4 uGlow;
uniform float uSpeed;
out vec4 fragColor;

void main()
{
    vec4 color = texture(uTexture, vTexCoord) * vColor;
    float pulse = 0.5 + 0.5 * sin(uTime * uSpeed);
    fragColor = vec4(color.rgb + uGlow.rgb * pulse * color.a, color.a);
}
```

**Using materials.**

- Assign a material to `SpriteRenderer.Material` or `Tilemap.Material`. Sprites with different materials batch separately: a draw breaks when the texture **or** the material changes.
- Assign a material to `MeshRenderer.Material` for 3D; without one, the renderer's color and texture use a built-in Standard material.
- **Validation.** The importer (and `brls build`) validates the JSON and records shaders and textures as dependencies. GLSL compiles when the material is first used, because compilation needs a GPU; `brls build` precompiles it.
- **Fallback.** An invalid material or a shader that fails to compile logs one error with the compiler output, and the sprite draws with the default material.
- **Reloading.** Editing a material, its shaders or its textures reloads it in the editor.

**Changing material properties from game code.** `MeshRenderer` overrides material properties for itself only, like
Unity's property blocks. Other renderers that share the material are unaffected:

```csharp
var renderer = GetComponent<MeshRenderer>()!;
renderer.SetMaterialColor("_BaseColor", Color.Red);          // sRGB, like the inspector
renderer.SetMaterialFloat("_Roughness", 0.2f);
renderer.SetMaterialVector("_EmissiveColor", new Vector4(2f, 1f, 0f, 1f));
renderer.SetMaterialTexture("_BaseColorMap", damagedTexture); // an AssetRef
renderer.ClearMaterialOverride("_Roughness");                 // back to the material's value
```

- **Scope.** Overrides apply to every submesh the renderer draws: its `Material`, the model's materials, or the built-in one.
- **How it draws.** The 3D pass draws the renderer with its own copy of each material. The copy is refreshed from the material every frame, so inspector edits still show, and then the overrides are applied. Overridden renderers do not share material batches.
- **Values only.** Blend mode, culling and render queue stay the material's. Setting `_BaseColor` alpha below 1 does not make an opaque material transparent.
- **Reserved names.** Properties the renderer sets (`uModel`, the light and shadow uniforms) are ignored, with one warning per renderer.
- **Not saved.** Overrides are runtime state, not saved with the scene. Set them from a component (`Start`, `Update`).

## 3D lighting

| Component | Settings |
|---|---|
| `Light` | `Type` (Directional, Point, Spot), `Color`, `Intensity`, `Range` (point, spot), `SpotAngle` and `InnerSpotAngle` (full cone angles), `Shadows`, `ShadowStrength`, `ShadowDistance` (directional) |
| `AmbientLight` | `Color` and `Intensity` of the light that reaches everything from all around (default when absent: blue-grey 0.25, 0.26, 0.3; black when the scene has an environment) |
| `SceneEnvironment` | `Sky` (an equirectangular 2:1 texture), `Intensity`, `Rotation`, `DrawSkybox`: image-based lighting and the skybox |
| `Camera` | `ToneMapping` (None, ACES) and `Exposure` for lit 3D scenes |

- **When a scene is lit.** A scene with an enabled `Light`, `AmbientLight` or `SceneEnvironment` is lit. One with neither draws Standard surfaces unlit, at full brightness, so existing scenes look unchanged.
- **Direction.** Directional and spot lights shine along the GameObject's forward (-Z). **GameObject > Light** creates them already pointing down.
- **Shading (Standard).** Physically based: GGX distribution, Smith geometry and Schlick Fresnel, with metallic-roughness, normal and occlusion maps.
  - Colors and textures are sRGB. Lighting is computed in linear space and written back as sRGB.
  - The camera's `Exposure` scales the result. Its `ToneMapping`, ACES (Narkowicz fit), rolls highlights off instead of clipping them at white.
  - A white light of intensity 1 lights a white surface facing it to full white.
  - Point and spot lights fade smoothly to zero at `Range`. The spot edge fades between the inner and outer cones.
  - Ambient light adds a diffuse term and a rough reflection, so metals are not black without lights.
  - **Image-based lighting** (`SceneEnvironment`):
    - Surfaces reflect the sky image. The reflection gets blurrier with roughness, which samples smaller mips; the image always loads with mipmaps.
    - They are also lit diffusely by its blurriest mip.
    - `DrawSkybox` draws the sky behind the scene, on a cube around the camera drawn first.
- **How many.** Up to 8 lights per frame: directional lights first, then the point and spot lights whose range comes closest to the camera. More logs one warning.
- **Shadows.** Lights with `Shadows` cast them from opaque and alpha-cutout meshes onto every Standard surface.
  - **Directional:** the first one. A 2048×2048 map covering the camera's view up to `ShadowDistance`, fit to a bounding sphere and moved in whole texels, so edges do not shimmer.
  - **Spot:** up to 2 per frame (the most important). A 1024×1024 perspective map of the cone, out to the range.
  - **Point:** 1 per frame. Six 90° faces in a 3×2 atlas of 512×512 faces, out to the range; the shader picks the face.
  - All are filtered with 3×3 PCF with a slope-scaled depth bias. Depth is packed into RGBA8 targets, so it works on every device.
  - **Cutout surfaces** (`_AlphaCutoff` above 0) cast the shape they draw. Transparent surfaces do not cast shadows.
- **Custom shaders** (with a custom vertex stage on meshes) can read the same uniforms. The renderer sets them on every material that declares them; material files cannot set them:
  - `vec4 uCameraPosition`;
  - `vec4 uAmbient` (w = 0 in an unlit scene);
  - `int uLightCount` and `mat4 uLight0`…`uLight7`, packed as documented on `LightingUniforms`;
  - `mat4 uShadowMatrix`, `vec4 uShadowParams` and `sampler2D uShadowMap`.
- **Editor previews.** Material and model previews are lit by a fixed key light and fill.
- **Profiling.** The shadow pass is the profiler sample `Render.Shadows`.

## 2D lighting

| Component | Settings |
|---|---|
| `Light2D` | `Kind` (Point, Spot), `Color`, `Intensity`, `Radius` (world units, scaled by the transform), `Core` (how much of the radius is fully bright), `Falloff`, a spot's `Angle` and `SoftCone`, `Shadows`, `ShadowStrength`, `ShadowSoftness`, `Height` (normal maps), and which sorting layers and orders it lights |
| `GlobalLight2D` | Ambient `Color` and `Intensity` (default when absent: dark blue-grey 0.15), and for which sorting layers and orders |
| `ShadowCaster2D` | `Shape` (Auto, Collider, Tiles, Sprite, Own), `Points` of its own shape, `LightInside` |

**Hierarchy > Create > 2D Light** makes them, and the [Scene view](../editor/editor.md#the-2d-scene) has handles for radius, cone and shape.

A scene without an enabled `Light2D` is unlit: none of what follows runs. With lights, `SceneRenderer`:

1. Draws the scene normally.
2. Clears a light buffer (a render target of the view's size) to the ambient color.
3. Adds every light to it. Plain point lights are soft discs, all in one draw; a light with a cone, a core, another falloff or something in its way is a quad with a shader.
4. Multiplies the light buffer over the scene.

**Characteristics:**

- **Coverage.** Sprites and tiles are lit with any material, because their own shaders have no part in it. The number of lights is unlimited.
- **Spots** shine along the object's own X (the red arrow), so a mirrored character's torch turns round with it.
- **Sorting orders.** With **All Orders** off a light reaches only the orders from **From Order** to **To Order**. The same for a global light; orders that no global light covers, when there is one, are not lit at all and keep their own colors: signs that glow, things in front. The view is then drawn in slices, one more picture of the view's size for each, at most 8.
- **Layers.** With **Whole Layers** on, a light reaches everything on the [layers](../engine/game-2d.md#what-is-drawn-over-what) from **From Layer** to **To Layer**, whatever its order. Name the same layer twice for one alone.
- **Saturation.** Light adds up and saturates at the sprite's own color: 8-bit buffer, no HDR.
- **Buffers** are kept per view size (the editor's Scene and Game views), and are released with the renderer.

### Shadows

Put a `ShadowCaster2D` on what stands in the way of light. **Auto** takes the solid parts of a tilemap's tiles (from its [tile set](../engine/tilemaps.md#tile-sets-brlstiles)), else the colliders on the object, else the sprite's rectangle; **Own** is a shape drawn in the Scene view.

- **Light Inside** is how deep light gets into a thing before its shadow begins: a crate is lit itself, a wall at its edge. At 0 all of it is in its own shadow.
- A light does not see the caster on its own object, nor one it is inside of.
- **How it works.** For each light the processor works out how far light gets in every direction, and puts it in a row of a texture. The light's quad compares with that row, with more samples for softer edges. There is no shadow map to draw, and it is the same on Vulkan, OpenGL 3.3, OpenGL ES 3.0 and WebGL 2.
- **Cost.** Lights and casters that did not change are not worked out again: next to nothing for a level that stands still. When all of a tilemap with 8400 outline edges moves, 32 lights take about 2.4 ms of the processor on Medium.
- **Quality** is a choice for a game's options, for all scenes: `Lighting2D.Quality`.

| `LightQuality2D` | Light buffer | Shadows | Normal maps |
|---|---|---|---|
| `Off` | half the resolution | none | no |
| `Low` | half the resolution | 8 lights, 512 directions | no |
| `Medium` | full | 32 lights, 1024 directions | yes |
| `High` | full | 64 lights, 2048 directions, softest edges | yes |
| `Auto` (default) | `Low` where the processor draws the picture, else `Medium` | | |

When more lights have shadows than that, those nearest to the middle of the view have them, and the others shine through.

### Normal maps

**Normal Map** on a `SpriteRenderer` or a `Tilemap` is a picture of the same layout whose colors say which way each pixel faces: red right, green up, blue out. Lights then show the bumps, the more the lower the light's **Height**. Flips and turns of the sprite are followed, and things without a normal map look as before. Only when something in the scene has one, the view's sprites are drawn a second time, into a buffer with the directions.

**Statistics:** `lights2d.drawn`, `lights2d.shadows`. **Profiler:** `Render.Lighting`. The pixels are checked on Vulkan and OpenGL by `Lighting2DTests`.

## 2D post-processing

`PostProcess2D` on a camera grades what it draws, after 2D lighting:

| Setting | Range | Neutral | Effect |
|---|---|---|---|
| `Saturation` | 0-2 | 1 | 0 is black and white |
| `Brightness` | 0-4 | 1 | Multiplier |
| `Contrast` | 0-4 | 1 | Around mid gray |
| `Tint` | color | white | Multiplied over the image |
| `Vignette` | 0-1 | 0 | Darkens the corners; 1 is black |

With every setting neutral, or the component disabled, nothing changes and nothing is added to the frame. Otherwise:

1. `SceneRenderer` draws the view, lighting included, into an offscreen buffer of the view's size.
2. The pass draws that buffer to the real target with `BuiltinShaders.PostProcess2D`.

Screen-space UI is drawn afterwards, so it keeps its colors. A game can animate the settings at run time, for example
fading `Saturation` to 0 when the player is disconnected.

**For pass authors.** The pass side is generic. An `IScenePass` that returns true from `WantsPostProcess(scene)` gets
`PostProcess(context, source, destination)`. Several passes chain in `Order`, through two buffers kept per view size.
`SceneViewOptions.PostProcessing = false` skips every effect.

## Limitations of 2D

- Particles draw no normals, and cast no shadows. A sprite casts the shadow of a shape, not of its transparent pixels.
- There is no HDR or bloom; post-processing is color grading only (no blur, no bloom).
- Sprites and tiles keep the built-in vertex stage; `vertexShader` is for meshes.
