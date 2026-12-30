// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.World2D.Rendering;

/// <summary>
/// Draws a scene's sprites and tilemaps with their materials. Scenes with an enabled <see cref="Light2D"/> are lit
/// (<see cref="Lights2D"/>), and the camera of a <see cref="Minimap2D"/> gets its markers.
/// </summary>
public sealed partial class SpriteScenePass(RenderServices services) : IScenePass
{
    private readonly Lights2D _lights = new(services);
    private readonly SpriteEffectMaterials _spriteEffects = new();
    private const int MostCopies = 1024;
    private readonly AxisPiece[] _across = new AxisPiece[MostCopies + 2];
    private readonly AxisPiece[] _down = new AxisPiece[MostCopies + 2];
    private readonly ILogger _logger = services.LoggerFactory.CreateLogger("Sprites");
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Component, object> _warned = [];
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

            // A circle to the farthest corner covers any rotation, and a pivot far outside the picture. An effect may glow beyond it.
            var radius = Vector2.Scale(size, new Vector2(MathF.Max(MathF.Abs(sprite.Pivot.X), MathF.Abs(1f - sprite.Pivot.X)), MathF.Max(MathF.Abs(sprite.Pivot.Y), MathF.Abs(1f - sprite.Pivot.Y)))).Magnitude;
            if (IsBeside(visible, position, radius) && (_spriteEffects.Of(sprite.GameObject) is null || IsBeside(visible, position, radius + size.Magnitude)))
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
            var sorting = Sorting2D.Of(sprite);
            var place = sorting.PlaceIn(context);
            WarnOfOrder(context.Scene, sprite, sprite.SortingOrder);
            if (sprite.DrawMode != SpriteDrawMode.Simple && size is { X: > 0f, Y: > 0f })
            {
                DrawPieces(batch, sprite, part, source ?? new Rect(0f, 0f, texture.Width, texture.Height), position, size, Vector2.Abs((Vector2)scale), flip, material, -sorting.Order, place, visible);
                drawn++;
                continue;
            }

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

            batch.Draw(texture, position, size, sprite.Color, transform.Rotation2D, pivot, source, flip, -sorting.Order, material, place);
            if (_lights.WantsBumps)
            {
                var from = -Vector2.Scale(pivot, size);
                _lights.Add(texture, sprite.NormalMap, position, from, from + size, transform.Rotation2D, source, flip, -sorting.Order, place, sprite.Color.A);
            }

            drawn++;
        }

        foreach (var tilemap in context.Scene.World.Pool<Tilemap>().InOrder())
        {
            if (tilemap.IsActiveAndEnabled && tilemap.Count > 0 && !tilemap.Tiles.Texture.IsNone && !context.IsHidden(tilemap.GameObject))
            {
                DrawTilemap(context, tilemap, visible, ref drawn, ref culled);
            }
        }

        context.Count(RenderStatistics.SpritesDrawn, drawn);
        context.Count(RenderStatistics.SpritesCulled, culled);
    }

    private static bool IsBeside(Rect visible, Vector2 position, float radius) =>
        position.X + radius < visible.Min.X || position.X - radius > visible.Max.X || position.Y + radius < visible.Min.Y || position.Y - radius > visible.Max.Y;

    /// <summary>A sprite cut by its border, or repeated: only the copies in view, and not too many of them.</summary>
    /// <param name="frame">What it shows of the texture.</param>
    private void DrawPieces(SpriteBatch batch, SpriteRenderer sprite, in TexturePart part, Rect frame, Vector2 position, Vector2 size, Vector2 scale, SpriteFlip flip, Material? material, float depth, SpritePlace place, Rect visible)
    {
        var texel = scale / services.Resources.PixelsPerUnit(sprite.Texture);
        var border = sprite.Border == default ? part.Border : sprite.Border;
        var (tiled, rotation) = (sprite.DrawMode == SpriteDrawMode.Tiled, sprite.Transform.Rotation2D);
        var (flipX, flipY) = ((flip & SpriteFlip.Horizontal) != 0, (flip & SpriteFlip.Vertical) != 0);
        var corner = -Vector2.Scale(sprite.Pivot, size);
        var (from, to) = (new Vector2(float.NegativeInfinity, float.NegativeInfinity), new Vector2(float.PositiveInfinity, float.PositiveInfinity));
        if (rotation == 0f)
        {
            (from, to) = (visible.Min - position - corner, visible.Max - position - corner);
            (from.X, to.X) = flipX ? (size.X - to.X, size.X - from.X) : (from.X, to.X);
            (from.Y, to.Y) = flipY ? (size.Y - to.Y, size.Y - from.Y) : (from.Y, to.Y);
        }

        var moved = sprite.Scroll * services.Resources.Time;
        var across = SliceAxis.Cut(_across, size.X, frame.Width, border.X, border.Z, texel.X, tiled, flipX ? -moved.X : moved.X, from.X, to.X);
        var down = SliceAxis.Cut(_down, size.Y, frame.Height, border.W, border.Y, texel.Y, tiled, flipY ? -moved.Y : moved.Y, from.Y, to.Y); // from the bottom
        if (across < 0 || down < 0 || (tiled && across * down > MostCopies))
        {
            if (_warned.TryAdd(sprite, sprite))
            {
                LogTooManyCopies(_logger, sprite.GameObject.Name, MostCopies);
            }

            tiled = false;
            across = SliceAxis.Cut(_across, size.X, frame.Width, border.X, border.Z, texel.X);
            down = SliceAxis.Cut(_down, size.Y, frame.Height, border.W, border.Y, texel.Y);
        }

        var sliver = tiled ? 0.02f : 0f; // of a repeated piece: rounding must not ask for the texel beside it
        foreach (ref readonly var y in _down.AsSpan(0, down))
        {
            foreach (ref readonly var x in _across.AsSpan(0, across))
            {
                var low = corner + new Vector2(flipX ? size.X - x.To : x.From, flipY ? size.Y - y.To : y.From);
                var high = corner + new Vector2(flipX ? size.X - x.From : x.To, flipY ? size.Y - y.From : y.To);
                var source = Rect.FromMinMax(
                    new Vector2(frame.X + x.SourceFrom + sliver, frame.Y + frame.Height - y.SourceTo + sliver),
                    new Vector2(frame.X + x.SourceTo - sliver, frame.Y + frame.Height - y.SourceFrom - sliver));
                batch.DrawBox(part.Texture, position, low, high, sprite.Color, rotation, source, flip, depth, material, place);
                if (_lights.WantsBumps)
                {
                    _lights.Add(part.Texture, sprite.NormalMap, position, low, high, rotation, source, flip, depth, place, sprite.Color.A);
                }
            }
        }
    }

    private void WarnOfOrder(Scene scene, Component thing, int order)
    {
        if (order is < -SortingLayers.MostOrder or > SortingLayers.MostOrder && scene.SortingLayers.All.Count > 1 && _warned.TryAdd(thing, thing))
        {
            LogOrderTooFar(_logger, thing.GameObject.Name, order, SortingLayers.MostOrder);
        }
    }

    [LoggerMessage(EventId = 3017, Level = LogLevel.Warning, Message = "{Object} would repeat its picture more than {Most} times in view; it is stretched instead. Give it a larger picture or fewer pixels per unit")]
    private static partial void LogTooManyCopies(ILogger logger, string @object, int most);

    [LoggerMessage(EventId = 3018, Level = LogLevel.Warning, Message = "The sorting order {Order} of {Object} counts as {Most}: with drawing layers in the project it can go no further")]
    private static partial void LogOrderTooFar(ILogger logger, string @object, int order, int most);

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
    private void DrawTilemap(ScenePassContext context, Tilemap tilemap, Rect visible, ref int drawn, ref int culled)
    {
        var batch = context.Batch;
        var tiles = tilemap.Tiles;
        WarnOfOrder(context.Scene, tilemap, tilemap.SortingOrder);
        var byRows = context.Scene.SortingLayers.SortsByY(tilemap.SortingLayer) && SortingGroup2D.Of(tilemap.GameObject) is null;
        var sorting = Sorting2D.Of(tilemap, tilemap.SortingLayer, tilemap.SortingOrder, tilemap.SortingOffset);
        var among = sorting.PlaceIn(context);
        var offset = tilemap.SortingOffset * MathF.Abs(tilemap.Transform.LossyScale.Y);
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
            var at = byRows ? among with { Y = corner.Y + offset } : among;
            place.Draw(batch, texture, cell, tile, tilemap.Color, -sorting.Order, look, at);
            if (_lights.WantsBumps)
            {
                var (position, extent, rotation, source, flip) = place.At(cell, tile);
                _lights.Add(texture, tilemap.NormalMap, position, Vector2.Zero, extent, rotation, source, flip, -sorting.Order, at, tilemap.Color.A);
            }

            drawn++;
        }
    }
}
