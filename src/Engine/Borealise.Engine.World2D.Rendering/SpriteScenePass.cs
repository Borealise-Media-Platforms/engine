// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-26.

using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.World2D.Rendering;

/// <summary>
/// Draws a scene's sprites and tilemaps with their materials. Scenes with an enabled <see cref="Light2D"/> are lit: a
/// light buffer is cleared to the ambient color (<see cref="GlobalLight2D"/>), each light adds a soft disc, and the
/// buffer is multiplied over the rendered view.
/// </summary>
public sealed class SpriteScenePass(RenderServices services) : IScenePass
{
    private static readonly Color DefaultAmbient = new(0.15f, 0.15f, 0.2f);
    private readonly Dictionary<(int Width, int Height), RenderTarget2D> _lightBuffers = []; // one per view size (editor: scene + game view)
    private readonly List<Light2D> _lights = [];
    private readonly SpriteEffectMaterials _spriteEffects = new();
    private Texture2D? _lightDisc;
    private Material? _additive;
    private Material? _multiply;
    private Shader? _postShader;
    private Material? _post;

    public int Order => 200;

    public void Draw(ScenePassContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var sample = Core.Diagnostics.Profiler.Sample("Render.Sprites");
        var resources = services.Resources;
        var batch = context.Batch;
        var visible = context.View.VisibleWorldBounds;
        int drawn = 0, culled = 0;
        _spriteEffects.Begin(context.Scene);
        foreach (var sprite in context.Scene.World.Pool<SpriteRenderer>().InOrder())
        {
            if (sprite.Texture.IsNone || !sprite.IsActiveAndEnabled || context.IsHidden(sprite.GameObject))
            {
                continue;
            }

            var transform = sprite.Transform;
            var scale = transform.LossyScale;
            var size = Vector2.Scale(sprite.Size, Vector2.Abs((Vector2)scale));
            var position = (Vector2)transform.Position;

            // Conservative bounding circle: covers any pivot and rotation.
            var radius = size.Magnitude;
            if (position.X + radius < visible.Min.X || position.X - radius > visible.Max.X
                || position.Y + radius < visible.Min.Y || position.Y - radius > visible.Max.Y)
            {
                culled++;
                continue;
            }

            var flip = SpriteFlip.None;
            if (sprite.FlipX ^ (scale.X < 0f))
            {
                flip |= SpriteFlip.Horizontal;
            }

            if (sprite.FlipY ^ (scale.Y < 0f))
            {
                flip |= SpriteFlip.Vertical;
            }

            var source = sprite.SourceRect is { Width: > 0f, Height: > 0f } rect ? rect : (Rect?)null;
            var (texture, material, pivot) = (resources.GetTexture(sprite.Texture), resources.GetMaterial(sprite.Material), sprite.Pivot);
            if (material is null && _spriteEffects.Of(sprite.GameObject) is { } effects)
            {
                var frame = source ?? new Rect(0f, 0f, texture.Width, texture.Height);
                material = _spriteEffects.Get(services.Renderer.Device, effects, texture, frame, tile: false, resources.Time);
                if (SpriteEffectMaterials.Reach(effects) is > 0f and var reach)
                {
                    // Room around the picture for a rim or a glow; the picture itself stays where it is.
                    source = new Rect(frame.X - reach, frame.Y - reach, frame.Width + (2f * reach), frame.Height + (2f * reach));
                    var room = new Vector2(size.X * reach / frame.Width, size.Y * reach / frame.Height);
                    var larger = size + (room * 2f);
                    pivot = new Vector2(larger.X > 0f ? ((pivot.X * size.X) + room.X) / larger.X : 0.5f, larger.Y > 0f ? ((pivot.Y * size.Y) + room.Y) / larger.Y : 0.5f);
                    size = larger;
                }
            }

            batch.Draw(texture, position, size, sprite.Color, transform.Rotation2D, pivot, source, flip, -sprite.SortingOrder, material);
            drawn++;
        }

        foreach (var tilemap in context.Scene.World.Pool<Tilemap>().InOrder())
        {
            if (tilemap.IsActiveAndEnabled && tilemap.Count > 0 && !tilemap.Tiles.Texture.IsNone && !context.IsHidden(tilemap.GameObject))
            {
                DrawTilemap(batch, tilemap, visible, ref drawn, ref culled);
            }
        }

        context.Count(RenderStatistics.SpritesDrawn, drawn);
        context.Count(RenderStatistics.SpritesCulled, culled);
    }

    /// <summary>2D lighting: multiplies the light buffer over what the view drew.</summary>
    public void Composite(ScenePassContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var sample = Core.Diagnostics.Profiler.Sample("Render.Lighting");
        _lights.Clear();
        foreach (var light in context.Scene.World.Pool<Light2D>().Components)
        {
            if (light.IsActiveAndEnabled)
            {
                _lights.Add(light);
            }
        }

        context.Count(RenderStatistics.Lights2D, _lights.Count);
        if (_lights.Count == 0)
        {
            return;
        }

        var renderer = services.Renderer;
        var device = renderer.Device;
        var target = context.Target;
        var width = target?.Width ?? device.BackBufferWidth;
        var height = target?.Height ?? device.BackBufferHeight;
        if (!_lightBuffers.TryGetValue((width, height), out var lightBuffer))
        {
            if (_lightBuffers.Count >= 4)
            {
                DisposeBuffers(); // views were resized: start over rather than keep stale sizes
            }

            lightBuffer = device.CreateRenderTarget(width, height, SamplerState.LinearClamp, "Lighting.Buffer");
            _lightBuffers[(width, height)] = lightBuffer;
        }

        _lightDisc ??= CreateLightDisc(device);
        _additive ??= new Material(renderer.DefaultMaterial.Shader, BlendMode.Additive, "Lighting/Additive");
        _multiply ??= new Material(renderer.DefaultMaterial.Shader, BlendMode.Multiply, "Lighting/Multiply");

        var global = context.Scene.FindActive<GlobalLight2D>();
        var ambient = global is null ? DefaultAmbient : global.Color * global.Intensity;
        var lightsBatch = renderer.Begin(context.View, SpriteSortMode.Deferred, _additive, lightBuffer);
        device.Clear(new Color(ambient.R, ambient.G, ambient.B, 1f));
        foreach (var light in _lights)
        {
            var scale = light.Transform.LossyScale;
            var diameter = 2f * light.Radius * MathF.Max(MathF.Abs(scale.X), MathF.Abs(scale.Y));
            var color = light.Color * light.Intensity;
            lightsBatch.Draw(_lightDisc, (Vector2)light.Transform.Position, new Vector2(diameter, diameter), new Color(color.R, color.G, color.B, 1f));
        }

        renderer.End();

        var screen = new Camera2D(width, height) { Position = new Vector2(width * 0.5f, height * 0.5f) };
        screen.UsePixelUnits();
        var composite = renderer.Begin(screen, SpriteSortMode.Deferred, _multiply, target);
        composite.Draw(lightBuffer, new Vector2(width * 0.5f, height * 0.5f), new Vector2(width, height), Color.White);
        renderer.End();
    }

    /// <summary>The main camera's <see cref="PostProcess2D"/>, when it changes anything.</summary>
    public bool WantsPostProcess(Scene scene) => Effects(scene) is not null;

    /// <summary>Grades the frame (<see cref="BuiltinShaders.PostProcess2D"/>) as the main camera's <see cref="PostProcess2D"/> says.</summary>
    public void PostProcess(ScenePassContext context, RenderTarget2D source, RenderTarget2D? destination)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(source);
        using var sample = Core.Diagnostics.Profiler.Sample("Render.PostProcess");
        var effects = Effects(context.Scene);
        var renderer = services.Renderer;
        _postShader ??= renderer.Device.CreateShader(BuiltinShaders.PostProcess2D);
        _post ??= new Material(_postShader, BlendMode.Opaque, "PostProcess2D");
        _post.SetVector("uGrade", new Vector4(effects?.Saturation ?? 1f, effects?.Brightness ?? 1f, effects?.Contrast ?? 1f, effects?.Vignette ?? 0f));
        var tint = effects?.Tint ?? Color.White;
        _post.SetVector("uTint", new Vector4(tint.R, tint.G, tint.B, 1f));

        var (width, height) = (source.Width, source.Height);
        var screen = new Camera2D(width, height) { Position = new Vector2(width * 0.5f, height * 0.5f) };
        screen.UsePixelUnits();
        var batch = renderer.Begin(screen, SpriteSortMode.Deferred, _post, destination);
        batch.Draw(source, new Vector2(width * 0.5f, height * 0.5f), new Vector2(width, height), Color.White);
        renderer.End();
    }

    private static PostProcess2D? Effects(Scene scene) =>
        scene.MainCamera?.GameObject.GetComponent<PostProcess2D>() is { IsActiveAndEnabled: true, IsNeutral: false } effects ? effects : null;

    public void Dispose()
    {
        DisposeBuffers();
        _spriteEffects.Dispose();
        _postShader?.Dispose();
        _postShader = null;
        _post = null;
        _lightDisc?.Dispose();
        _lightDisc = null;
    }

    private void DisposeBuffers()
    {
        foreach (var buffer in _lightBuffers.Values)
        {
            buffer.Dispose();
        }

        _lightBuffers.Clear();
    }

    /// <summary>White disc fading to black at the edge with a smooth (squared) falloff.</summary>
    private static Texture2D CreateLightDisc(IGraphicsDevice device)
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

    /// <summary>
    /// A tile without the outermost sliver of its texels. Where the edge of a tile falls between two pixels, rounding may ask for
    /// the texel just outside, which is another tile of the sheet: thin lines across the map. Too little to see otherwise.
    /// </summary>
    private static Rect WithinTile(Rect tile)
    {
        const float Sliver = 0.02f;
        return new Rect(tile.X + Sliver, tile.Y + Sliver, tile.Width - (2f * Sliver), tile.Height - (2f * Sliver));
    }

    /// <summary>The painted cells in view: a big map costs what is seen of it, a small one is gone through whole.</summary>
    private static IEnumerable<TileCell> Near(Tilemap tilemap, Vector2 size, Rect visible)
    {
        var origin = tilemap.CellToWorld(0, 0);
        double left = Math.Floor((visible.Min.X - origin.X) / size.X) - 2, right = Math.Ceiling((visible.Max.X - origin.X) / size.X) + 2;
        double bottom = Math.Floor((visible.Min.Y - origin.Y) / size.Y) - 2, top = Math.Ceiling((visible.Max.Y - origin.Y) / size.Y) + 2;
        return (right - left + 1) * (top - bottom + 1) < tilemap.Count ? Within(tilemap, (int)left, (int)right, (int)bottom, (int)top) : tilemap.EnumerateTiles();
    }

    private static IEnumerable<TileCell> Within(Tilemap tilemap, int left, int right, int bottom, int top)
    {
        for (var y = bottom; y <= top; y++)
        {
            for (var x = left; x <= right; x++)
            {
                if (tilemap.GetCell(x, y) is { Tile: >= 0 } cell)
                {
                    yield return cell;
                }
            }
        }
    }

    /// <summary>Draws the painted cells that overlap the view; each cell is culled by a bounding circle like sprites.</summary>
    private void DrawTilemap(SpriteBatch batch, Tilemap tilemap, Rect visible, ref int drawn, ref int culled)
    {
        var tiles = tilemap.Tiles;
        var texture = services.Resources.GetTexture(tiles.Texture);
        var material = services.Resources.GetMaterial(tilemap.Material);
        var effects = material is null ? _spriteEffects.Of(tilemap.GameObject) : null;
        var transform = tilemap.Transform;
        var scale = transform.LossyScale;
        var size = Vector2.Scale(tilemap.CellSize, Vector2.Abs((Vector2)scale));
        var radius = size.Magnitude;
        var mirrored = (scale.X < 0f ? TileTurn.FlipX : TileTurn.None) | (scale.Y < 0f ? TileTurn.FlipY : TileTurn.None);
        var rotation = transform.Rotation2D; // worked out up the parents each time: once for the map, not once a tile
        foreach (var cell in rotation == 0f && scale is { X: > 0f, Y: > 0f } ? Near(tilemap, size, visible) : tilemap.EnumerateTiles())
        {
            var corner = tilemap.CellToWorld(cell.X, cell.Y);
            if (corner.X + radius < visible.Min.X || corner.X - radius > visible.Max.X || corner.Y + radius < visible.Min.Y || corner.Y - radius > visible.Max.Y)
            {
                culled++;
                continue;
            }

            // Drawn from the cell's corner, so that neighbours share it to the last digit; one with a quarter turn to the
            // left turns about the corner to the right of it.
            var turn = cell.Turn ^ mirrored;
            var (flipX, flipY, swapped) = turn.Look();
            if (turn != TileTurn.None)
            {
                corner = tilemap.CellToWorld(cell.X + (swapped != (scale.X < 0f) ? 1 : 0), cell.Y + (scale.Y < 0f ? 1 : 0));
            }

            var flip = (flipX ? SpriteFlip.Horizontal : SpriteFlip.None) | (flipY ? SpriteFlip.Vertical : SpriteFlip.None);
            var tile = tiles.SourceRect(tiles.Shown(cell.Tile, services.Resources.Time));
            var look = effects is null ? material : _spriteEffects.Get(services.Renderer.Device, effects, texture, tile, tile: true, services.Resources.Time);
            batch.Draw(texture, corner, swapped ? new Vector2(size.Y, size.X) : size, tilemap.Color, swapped ? rotation + 90f : rotation, Vector2.Zero, WithinTile(tile), flip, -tilemap.SortingOrder, look);
            drawn++;
        }
    }
}
