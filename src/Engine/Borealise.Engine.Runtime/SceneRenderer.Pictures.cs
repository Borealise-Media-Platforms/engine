// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Microsoft.Extensions.Logging;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Runtime;

public sealed partial class SceneRenderer
{
    private readonly Dictionary<Guid, Picture> _pictures = [];
    private Material? _copy;

    private sealed class Picture(RenderTarget2D target, int revision)
    {
        public RenderTarget2D Target { get; } = target;

        /// <summary>Of the assets when its size was read.</summary>
        public int Revision { get; } = revision;

        public Camera? Drawn { get; set; }

        public double At { get; set; }
    }

    /// <summary>
    /// Draws the cameras with a <see cref="Camera.Picture"/>, those that are due (<see cref="Camera.PicturesPerSecond"/>). A picture that
    /// no camera draws any more keeps the last thing it showed until another scene is rendered.
    /// </summary>
    /// <param name="atMost">So many times a second, whatever the cameras say; 0 leaves it to them.</param>
    public void RenderPictures(Scene scene, float atMost = 0f)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var cameras = SceneCameras.OnPictures(scene);
        if (cameras.Count == 0 && _pictures.Count == 0)
        {
            return;
        }

        foreach (var (id, old) in _pictures.Where(p => p.Value.Drawn?.GameObject.Scene != scene && !cameras.Exists(c => c.Picture.Guid == p.Key)).ToList())
        {
            Release(id, old);
        }

        var now = _clock.Elapsed.TotalSeconds;
        foreach (var camera in cameras)
        {
            if (PictureOf(camera.Picture) is not { } picture)
            {
                continue;
            }

            (camera.ViewportSize, camera.ViewportOrigin) = (new Vector2(picture.Target.Width, picture.Target.Height), Vector2.Zero);
            var often = camera.PicturesPerSecond > 0f && atMost > 0f ? MathF.Min(camera.PicturesPerSecond, atMost) : MathF.Max(camera.PicturesPerSecond, atMost);
            if (picture.Drawn is not null && ReferenceEquals(picture.Drawn, camera) && often > 0f && now - picture.At < 1d / often)
            {
                continue;
            }

            (picture.Drawn, picture.At) = (camera, now);

            // Drawn beside the picture and copied: a camera that sees its own picture shows what was in it before.
            var (width, height) = (picture.Target.Width, picture.Target.Height);
            var buffer = Buffer("Camera.View", width, height, depth: true);
            Render(scene, camera, width, height, buffer);
            _copy ??= renderer.CreateSpriteMaterial(BlendMode.Opaque, "Camera/Copy");
            var screen = new Camera2D(width, height) { Position = new Vector2(width * 0.5f, height * 0.5f) };
            screen.UsePixelUnits();
            renderer.Begin(screen, SpriteSortMode.Deferred, _copy, picture.Target).Draw(buffer, new Vector2(width * 0.5f, height * 0.5f), new Vector2(width, height), Color.White);
            renderer.End();
        }
    }

    private Picture? PictureOf(AssetRef asset)
    {
        var revision = resources.Revision;
        if (_pictures.TryGetValue(asset.Guid, out var picture))
        {
            if (picture.Revision == revision)
            {
                return picture;
            }

            Release(asset.Guid, picture);
        }

        if (resources.ReadPicture(asset) is not { } settings)
        {
            return null;
        }

        var target = renderer.Device.CreateRenderTarget(settings.Width, settings.Height, settings.Smooth ? SamplerState.LinearClamp : SamplerState.PointClamp, "Camera.Picture");
        resources.SetRuntimeTexture(asset.Guid, target);
        return _pictures[asset.Guid] = new Picture(target, revision);
    }

    private void Release(Guid id, Picture picture)
    {
        resources.SetRuntimeTexture(id, null);
        picture.Target.Dispose();
        _pictures.Remove(id);
    }

    private void DisposePictures()
    {
        foreach (var (id, picture) in _pictures.ToList())
        {
            Release(id, picture);
        }
    }
}
