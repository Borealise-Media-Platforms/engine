// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.World2D.Rendering;

/// <summary>
/// Lights what a view drew: a light buffer is cleared to the ambient color, each light adds itself to it, and it is multiplied over
/// the view, or over the slices of it that not all lights reach. Nothing of it runs in a scene without lights.
/// </summary>
internal sealed class Lights2D(RenderServices services) : IDisposable
{
    /// <summary>So many slices at most: each is another picture of the view's size.</summary>
    private const int MostCuts = 7;

    private static readonly Color DefaultAmbient = new(0.15f, 0.15f, 0.2f);
    private readonly Dictionary<(string Name, int Width, int Height), (RenderTarget2D Target, long Asked)> _buffers = []; // of each view's size
    private readonly List<(Light2D Light, int Row)> _lights = [];
    private readonly List<GlobalLight2D> _globals = [];
    private readonly List<Bump> _bumps = [];
    private readonly Dictionary<Texture2D, Material> _normalMaterials = new(ReferenceEqualityComparer.Instance);
    private readonly List<Material> _lightMaterials = [];
    private readonly List<Material> _bumpMaterials = [];
    private readonly ShadowRows _shadows = new();
    private Texture2D? _disc;
    private Material? _additive;
    private Material? _multiply;
    private Material? _flat;
    private Shader? _light;
    private Shader? _bumpLight;
    private Shader? _normals;
    private LightQuality2D _quality;
    private long _views;
    private bool _lit; // also when all its lights are out of view

    /// <summary>Something drawn, to be drawn again into the buffer that says which way things face.</summary>
    private readonly record struct Bump(Texture2D Texture, Texture2D? Normal, Vector2 Position, Vector2 Size, float Rotation, Vector2 Pivot, Rect? Source, SpriteFlip Flip, float Depth, float Alpha);

    /// <summary>Whether this view's sprites are to be told to <see cref="Add"/>: it is lit and something in it has a normal map.</summary>
    public bool WantsBumps { get; private set; }

    /// <summary>Finds the lights of the view, before anything of it is drawn.</summary>
    public void Begin(ScenePassContext context)
    {
        _lights.Clear();
        _globals.Clear();
        _bumps.Clear();
        (WantsBumps, _lit) = (false, false);
        if (!context.Options.SceneLighting || context.Camera3D?.GameObject.GetComponent<Minimap2D>() is { Unlit: true, Enabled: true })
        {
            return;
        }

        var scene = context.Scene;
        foreach (var light in scene.World.Pool<Light2D>().Components)
        {
            if (light.IsActiveAndEnabled && !context.IsHidden(light.GameObject))
            {
                _lights.Add((light, -1));
            }
        }

        context.Count(RenderStatistics.Lights2D, _lights.Count);
        if (_lights.Count == 0)
        {
            return;
        }

        _lit = true;
        foreach (var global in scene.World.Pool<GlobalLight2D>().Components)
        {
            if (global.IsActiveAndEnabled)
            {
                _globals.Add(global);
            }
        }

        _quality = Lighting2D.Quality != LightQuality2D.Auto ? Lighting2D.Quality : services.Renderer.Device.IsSoftware ? LightQuality2D.Low : LightQuality2D.Medium;
        if (_quality >= LightQuality2D.Medium)
        {
            foreach (var sprite in scene.World.Pool<SpriteRenderer>().Components)
            {
                WantsBumps |= !sprite.NormalMap.IsNone && sprite.IsActiveAndEnabled;
            }

            foreach (var tilemap in scene.World.Pool<Tilemap>().Components)
            {
                WantsBumps |= !tilemap.NormalMap.IsNone && tilemap.IsActiveAndEnabled;
            }
        }
    }

    public void Add(Texture2D texture, AssetRef normal, Vector2 position, Vector2 size, float rotation, Vector2 pivot, Rect? source, SpriteFlip flip, float depth, float alpha) =>
        _bumps.Add(new Bump(texture, normal.IsNone ? null : services.Resources.GetTexture(normal), position, size, rotation, pivot, source, flip, depth, alpha));

    /// <summary>Works out the shadows of the lights in view and where the view has to be cut for lights that do not reach everything.</summary>
    public IReadOnlyList<int> Slice(ScenePassContext context)
    {
        if (_lights.Count == 0)
        {
            return [];
        }

        var visible = context.View.VisibleWorldBounds;
        _lights.RemoveAll(l => !Touches(l.Light, visible));
        Shadows(context);
        var cuts = new SortedSet<int>();
        void Cut(int from, int to)
        {
            if (from > int.MinValue)
            {
                cuts.Add(from);
            }

            if (to < int.MaxValue)
            {
                cuts.Add(to + 1);
            }
        }

        foreach (var global in _globals.Where(g => !g.AllOrders && g.FromOrder <= g.ToOrder))
        {
            Cut(global.FromOrder, global.ToOrder);
        }

        foreach (var (light, _) in _lights.Where(l => !l.Light.AllOrders && l.Light.FromOrder <= l.Light.ToOrder))
        {
            if (cuts.Count < MostCuts)
            {
                Cut(light.FromOrder, light.ToOrder);
            }
        }

        return [.. cuts];
    }

    /// <summary>Lights the orders the context is about.</summary>
    public void Composite(ScenePassContext context)
    {
        if (!_lit)
        {
            return;
        }

        var (low, high) = (context.LowestOrder, context.HighestOrder);
        GlobalLight2D? global = null;
        foreach (var one in _globals)
        {
            global = global is null && (one.AllOrders || (one.FromOrder <= low && one.ToOrder >= high)) ? one : global;
        }

        if (global is null && _globals.Count > 0)
        {
            return; // these keep their own colors
        }

        var ambient = global is null ? DefaultAmbient : global.Color * global.Intensity;
        ambient = new Color(ambient.R, ambient.G, ambient.B, 1f);
        var renderer = services.Renderer;
        var device = renderer.Device;
        var target = context.Target;
        var (width, height) = (target?.Width ?? device.BackBufferWidth, target?.Height ?? device.BackBufferHeight);
        _multiply ??= new Material(renderer.DefaultMaterial.Shader, BlendMode.Multiply, "Lighting/Multiply");
        var reaching = _lights.FindAll(l => l.Light.AllOrders || (l.Light.FromOrder <= low && l.Light.ToOrder >= high));
        Texture2D picture = renderer.Batch.WhitePixel;
        var tint = ambient;
        if (reaching.Count > 0)
        {
            var bumps = WantsBumps && _bumps.Exists(b => b.Normal is not null && Within(b, low, high)) ? DrawNormals(context, width, height, low, high) : null;
            (picture, tint) = (DrawLights(context, reaching, ambient, bumps, width, height), Color.White);
        }

        var screen = new Camera2D(width, height) { Position = new Vector2(width * 0.5f, height * 0.5f) };
        screen.UsePixelUnits();
        var composite = renderer.Begin(screen, SpriteSortMode.Deferred, _multiply, target);
        composite.Draw(picture, new Vector2(width * 0.5f, height * 0.5f), new Vector2(width, height), tint);
        renderer.End();
    }

    private static bool Within(in Bump bump, int low, int high) => -bump.Depth >= low && -bump.Depth <= high;

    private static bool Touches(Light2D light, Rect view)
    {
        var (at, radius) = ((Vector2)light.Transform.Position, light.WorldRadius);
        return at.X + radius > view.Min.X && at.X - radius < view.Max.X && at.Y + radius > view.Min.Y && at.Y - radius < view.Max.Y;
    }

    private void Shadows(ScenePassContext context)
    {
        if (_quality == LightQuality2D.Off || context.Scene.World.Pool<ShadowCaster2D>().Components.Length == 0)
        {
            return;
        }

        var middle = context.View.Position;
        var most = _quality switch { LightQuality2D.Low => 8, LightQuality2D.Medium => 32, _ => ShadowRows.Rows };
        var casting = _lights.Where(l => l.Light.Shadows && l.Light.ShadowStrength > 0f).Select(l => l.Light).ToList();
        if (casting.Count > most)
        {
            casting = [.. casting.OrderBy(l => ((Vector2)l.Transform.Position - middle).Magnitude - l.WorldRadius).Take(most)];
        }

        if (casting.Count == 0)
        {
            return;
        }

        var (min, max) = (new Vector2(float.MaxValue, float.MaxValue), new Vector2(float.MinValue, float.MinValue));
        foreach (var light in casting)
        {
            var (at, reach) = ((Vector2)light.Transform.Position, Vector2.One * light.WorldRadius);
            (min, max) = (Vector2.Min(min, at - reach), Vector2.Max(max, at + reach));
        }

        _shadows.Begin(context.Scene, context.IsHidden, _quality switch { LightQuality2D.Low => 512, LightQuality2D.Medium => 1024, _ => 2048 }, Rect.FromMinMax(min, max));
        var any = 0;
        foreach (var light in casting)
        {
            if (_shadows.Of(light) is >= 0 and var row)
            {
                _lights[_lights.FindIndex(l => l.Light == light)] = (light, row);
                any++;
            }
        }

        context.Count(RenderStatistics.Shadows2D, any);
        if (any > 0)
        {
            _shadows.Upload(services.Renderer.Device);
        }
    }

    private RenderTarget2D DrawLights(ScenePassContext context, List<(Light2D Light, int Row)> lights, Color ambient, RenderTarget2D? normals, int width, int height)
    {
        var renderer = services.Renderer;
        var device = renderer.Device;
        if (_quality <= LightQuality2D.Low)
        {
            (width, height) = ((width + 1) / 2, (height + 1) / 2); // light is soft: nobody sees the difference but the graphics card
        }

        var buffer = Buffer("Lighting.Buffer", width, height, SamplerState.LinearClamp);
        _disc ??= CreateDisc(device);
        _additive ??= new Material(renderer.DefaultMaterial.Shader, BlendMode.Additive, "Lighting/Additive");
        device.SetRenderTarget(buffer);
        device.SetViewport(0, 0, width, height);
        var batch = renderer.Batch;
        batch.Begin(context.View.ViewProjection, SpriteSortMode.Deferred, _additive);
        device.Clear(ambient);
        var materials = normals is null ? _lightMaterials : _bumpMaterials;
        var used = 0;
        foreach (var (light, row) in lights)
        {
            var radius = light.WorldRadius;
            var (at, size) = ((Vector2)light.Transform.Position, new Vector2(2f * radius, 2f * radius));
            var color = light.Color * light.Intensity;
            if (normals is null && row < 0 && light is { Kind: LightKind2D.Point, Core: 0f, Falloff: 2f } && MathF.Max(color.R, MathF.Max(color.G, color.B)) <= 1f)
            {
                batch.Draw(_disc, at, size, new Color(color.R, color.G, color.B, 1f)); // all of these together are one draw
                continue;
            }

            if (used == materials.Count)
            {
                var shader = normals is null ? _light ??= device.CreateShader(Light2DShaders.Light) : _bumpLight ??= device.CreateShader(Light2DShaders.BumpLight);
                materials.Add(new Material(shader, BlendMode.Additive, "Lighting/Light"));
            }

            var material = materials[used++];
            var way = light.Direction;
            var half = light.Angle * 0.5f * Mathf.Deg2Rad;
            var spot = light.Kind == LightKind2D.Spot && light.Angle < 360f;
            var directions = MathF.Max(1f, _shadows.Directions);
            material.SetVector("uLight", new Vector4(color.R, color.G, color.B, light.Core));
            material.SetVector("uCone", new Vector4(way.X, way.Y, spot ? MathF.Cos(half) - 0.0001f : -2f, spot ? MathF.Cos(half * (1f - light.SoftCone)) + 0.0001f : -2f));
            material.SetVector("uShade", new Vector4(light.Falloff, row, directions, light.ShadowStrength));
            var side = _quality switch { LightQuality2D.High => 6f, LightQuality2D.Medium => 3f, _ => 1f };
            material.SetVector("uSoft", new Vector4(side, MathF.Max(0.5f, light.ShadowSoftness * 0.12f * directions / MathF.Tau), light.Height, 0f));
            material.SetVector("uBuffer", new Vector4(width, height, 0f, 0f));
            if (normals is not null)
            {
                material.SetTexture("uNormals", normals);
            }

            batch.Draw(row < 0 ? batch.WhitePixel : _shadows.Texture, at, size, Color.White, material: material);
        }

        batch.End();
        return buffer;
    }

    /// <summary>Which way everything in the view faces, as colors.</summary>
    private RenderTarget2D DrawNormals(ScenePassContext context, int width, int height, int low, int high)
    {
        var renderer = services.Renderer;
        var device = renderer.Device;
        var buffer = Buffer("Lighting.Normals", width, height, SamplerState.PointClamp);
        _normals ??= device.CreateShader(Light2DShaders.Normals);
        _flat ??= new Material(_normals, BlendMode.Alpha, "Lighting/Flat").SetFloat("uFlat", 1f).SetTexture("uNormalMap", renderer.Batch.WhitePixel);
        var batch = renderer.Begin(context.View, SpriteSortMode.BackToFront, _flat, buffer);
        device.Clear(new Color(0.5f, 0.5f, 1f, 1f));
        foreach (var bump in _bumps)
        {
            if (!Within(bump, low, high))
            {
                continue;
            }

            var (sin, cos) = MathF.SinCos(bump.Rotation * Mathf.Deg2Rad);
            var turn = new Color((cos * 0.5f) + 0.5f, (sin * 0.5f) + 0.5f, (int)bump.Flip / 3f, bump.Alpha);
            batch.Draw(bump.Texture, bump.Position, bump.Size, turn, bump.Rotation, bump.Pivot, bump.Source, bump.Flip, bump.Depth, bump.Normal is null ? null : NormalMaterial(bump.Normal));
        }

        renderer.End();
        return buffer;
    }

    private Material NormalMaterial(Texture2D normal)
    {
        if (!_normalMaterials.TryGetValue(normal, out var material))
        {
            foreach (var gone in _normalMaterials.Keys.Where(t => t.IsDisposed).ToList())
            {
                _normalMaterials.Remove(gone);
            }

            material = new Material(_normals!, BlendMode.Alpha, "Lighting/Normals").SetFloat("uFlat", 0f).SetTexture("uNormalMap", normal);
            _normalMaterials[normal] = material;
        }

        return material;
    }

    private RenderTarget2D Buffer(string name, int width, int height, SamplerState sampler)
    {
        _views++;
        if (!_buffers.TryGetValue((name, width, height), out var kept))
        {
            foreach (var (old, (target, _)) in _buffers.Where(b => b.Value.Asked < _views - 60).ToList())
            {
                target.Dispose(); // views were resized
                _buffers.Remove(old);
            }

            kept.Target = services.Renderer.Device.CreateRenderTarget(width, height, sampler, name);
        }

        _buffers[(name, width, height)] = (kept.Target, _views);
        return kept.Target;
    }

    public void Dispose()
    {
        foreach (var (target, _) in _buffers.Values)
        {
            target.Dispose();
        }

        _buffers.Clear();
        _shadows.Dispose();
        _normalMaterials.Clear();
        _lightMaterials.Clear();
        _bumpMaterials.Clear();
        _light?.Dispose();
        _bumpLight?.Dispose();
        _normals?.Dispose();
        _disc?.Dispose();
        (_light, _bumpLight, _normals, _disc, _flat) = (null, null, null, null, null);
    }

    /// <summary>White disc fading to black at the edge with a smooth (squared) falloff.</summary>
    private static Texture2D CreateDisc(IGraphicsDevice device)
    {
        const int Size = 128;
        var pixels = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var dx = ((x + 0.5f) / Size * 2f) - 1f;
                var dy = ((y + 0.5f) / Size * 2f) - 1f;
                var falloff = MathF.Max(0f, 1f - MathF.Sqrt((dx * dx) + (dy * dy)));
                var value = (byte)(falloff * falloff * 255f);
                var i = ((y * Size) + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (value, value, value, 255);
            }
        }

        return device.CreateTexture(Size, Size, pixels, SamplerState.LinearClamp, "Lighting.Disc");
    }
}
