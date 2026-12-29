// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.World2D.Rendering;

/// <summary>
/// Draws a scene's sprites and tilemaps with their materials. Scenes with an enabled <see cref="Light2D"/> are lit
/// (<see cref="Lights2D"/>), and the camera of a <see cref="Minimap2D"/> gets its markers.
/// </summary>
public sealed class SpriteScenePass(RenderServices services) : IScenePass
{
    private readonly Lights2D _lights = new(services);
    private readonly SpriteEffectMaterials _spriteEffects = new();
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
        _lights.Begin(context);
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

            var part = resources.GetSprite(sprite.Texture);
            var source = part.Source(sprite.SourceRect);
            var (texture, material, pivot) = (part.Texture, resources.GetMaterial(sprite.Material), sprite.Pivot);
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
            if (_lights.WantsBumps)
            {
                _lights.Add(texture, sprite.NormalMap, position, size, transform.Rotation2D, pivot, source, flip, -sprite.SortingOrder, sprite.Color.A);
            }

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
        _lights.Composite(context);
        if (context.HighestOrder == int.MaxValue && context.Camera3D?.GetComponent<Minimap2D>() is { IsActiveAndEnabled: true } map)
        {
            DrawMarkers(context, map);
        }
    }

    public IReadOnlyList<int> SliceAt(ScenePassContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var sample = Core.Diagnostics.Profiler.Sample("Render.Lighting");
        return _lights.Slice(context);
    }

    /// <summary>The signs of a map, over everything on it and never in the dark.</summary>
    private void DrawMarkers(ScenePassContext context, Minimap2D map)
    {
        var view = context.View;
        var batch = services.Renderer.Begin(view, SpriteSortMode.BackToFront, target: context.Target);
        foreach (var marker in context.Scene.World.Pool<MinimapMarker2D>().InOrder())
        {
            if (!marker.IsActiveAndEnabled || context.IsHidden(marker.GameObject))
            {
                continue;
            }

            var size = marker.Size * map.MarkerSize * 2f * view.HalfExtents.Y;
            var place = Vector2.Rotate((Vector2)marker.Transform.Position - view.Position, -view.Rotation);
            if (marker.KeepOnMap)
            {
                var room = Vector2.Max(view.HalfExtents - (Vector2.One * (size * 0.5f)), Vector2.Zero);
                place = new Vector2(Math.Clamp(place.X, -room.X, room.X), Math.Clamp(place.Y, -room.Y, room.Y));
            }

            var part = marker.Texture.IsNone ? TexturePart.Whole(batch.WhitePixel) : services.Resources.GetSprite(marker.Texture);
            var wide = part.Rect.Height > 0f ? part.Rect.Width / part.Rect.Height : 1f;
            batch.Draw(part.Texture, view.Position + Vector2.Rotate(place, view.Rotation), new Vector2(size * wide, size), marker.Color, marker.Turns ? marker.Transform.Rotation2D : view.Rotation, source: part.Source(default), depth: -marker.Order);
        }

        services.Renderer.End();
    }

    /// <summary>The camera's <see cref="PostProcess2D"/>, or the main one's for a view without a camera, when it changes anything.</summary>
    public bool WantsPostProcess(Scene scene) => WantsPostProcess(scene, null);

    public bool WantsPostProcess(Scene scene, Camera? camera) => Effects(scene, camera) is not null;

    /// <summary>Grades the frame (<see cref="BuiltinShaders.PostProcess2D"/>) as the main camera's <see cref="PostProcess2D"/> says.</summary>
    public void PostProcess(ScenePassContext context, RenderTarget2D source, RenderTarget2D? destination)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(source);
        using var sample = Core.Diagnostics.Profiler.Sample("Render.PostProcess");
        var effects = Effects(context.Scene, context.Camera3D);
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

    private static PostProcess2D? Effects(Scene scene, Camera? camera) =>
        (camera ?? scene.MainCamera)?.GameObject.GetComponent<PostProcess2D>() is { IsActiveAndEnabled: true, IsNeutral: false } effects ? effects : null;

    public void Dispose()
    {
        _lights.Dispose();
        _spriteEffects.Dispose();
        _postShader?.Dispose();
        _postShader = null;
        _post = null;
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
        var place = new TilePlacement(tilemap);
        var size = place.CellSize;
        var radius = size.Magnitude;
        foreach (var cell in place.IsStraight ? Near(tilemap, size, visible) : tilemap.EnumerateTiles())
        {
            var corner = tilemap.CellToWorld(cell.X, cell.Y);
            if (corner.X + radius < visible.Min.X || corner.X - radius > visible.Max.X || corner.Y + radius < visible.Min.Y || corner.Y - radius > visible.Max.Y)
            {
                culled++;
                continue;
            }

            var tile = tiles.SourceRect(tiles.Shown(cell.Tile, services.Resources.Time));
            var look = effects is null ? material : _spriteEffects.Get(services.Renderer.Device, effects, texture, tile, tile: true, services.Resources.Time);
            place.Draw(batch, texture, cell, tile, tilemap.Color, -tilemap.SortingOrder, look);
            if (_lights.WantsBumps)
            {
                var (position, extent, rotation, source, flip) = place.At(cell, tile);
                _lights.Add(texture, tilemap.NormalMap, position, extent, rotation, Vector2.Zero, source, flip, -tilemap.SortingOrder, tilemap.Color.A);
            }

            drawn++;
        }
    }
}
