// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-13.

using Borealise.Engine.Graphics;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.WatchTogether;

/// <summary>
/// A decoded video shown on a texture the rest of the engine already knows how to draw: sprites and materials that
/// reference <see cref="Asset"/> show the newest frame, in the world or in the UI. The decoder thread only copies into a
/// waiting buffer; <see cref="Upload"/> moves it to the GPU on the graphics thread, once per frame.
/// </summary>
public sealed class VideoSurface : IDisposable
{
    private readonly IGraphicsDevice _device;
    private readonly ResourceCache _resources;
    private readonly Lock _gate = new();
    private byte[] _ready = [];
    private byte[] _next = [];
    private (int Width, int Height) _readySize;
    private bool _readyFull;
    private Texture2D? _texture;

    public VideoSurface(IGraphicsDevice device, ResourceCache resources, string name = "Video")
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(resources);
        (_device, _resources, Name) = (device, resources, name);
    }

    /// <summary>What <see cref="Asset"/> points at; the texture is published under it while the surface lives.</summary>
    public Guid TextureId { get; } = Guid.NewGuid();

    public string Name { get; }

    /// <summary>The address a sprite or a material draws the video from.</summary>
    public AssetRef Asset => new(TextureId);

    /// <summary>The texture showing the newest uploaded frame; null before the first one.</summary>
    public Texture2D? Texture => _texture;

    public int Width => _texture?.Width ?? 0;

    public int Height => _texture?.Height ?? 0;

    /// <summary>Width over height (0 until a frame arrived); for sizing the screen without stretching the picture.</summary>
    public float AspectRatio => Height > 0 ? (float)Width / Height : 0f;

    /// <summary>Frames that reached the texture.</summary>
    public long FramesUploaded { get; private set; }

    /// <summary>Frames the decoder finished while an older one still waited: only the newest is shown.</summary>
    public long FramesDropped { get; private set; }

    /// <summary>
    /// Hands over one decoded frame (from the decoder's thread). The pixels are copied, so the backend may reuse its
    /// buffer as soon as this returns; a frame still waiting for <see cref="Upload"/> is dropped, keeping the newest.
    /// </summary>
    public void Present(IVideoFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var (width, height) = (frame.Width, frame.Height);
        var size = width * height * 4;
        if (width <= 0 || height <= 0 || frame.Pixels.Length < size)
        {
            return; // a broken frame; the next one still shows
        }

        lock (_gate)
        {
            if (_readyFull)
            {
                FramesDropped++;
            }

            (_ready, _next) = (_next, _ready);
            if (_ready.Length < size)
            {
                _ready = new byte[size];
            }

            frame.Pixels[..size].CopyTo(_ready);
            _readySize = (width, height);
            _readyFull = true;
        }
    }

    /// <summary>
    /// Uploads the frame waiting since the last call (graphics thread, once per frame). The texture is made on the first
    /// frame and remade when the video's size changes (a stream switching resolution), which is the only time it is
    /// replaced — sprites and materials keep drawing it by <see cref="Asset"/>.
    /// </summary>
    public void Upload()
    {
        lock (_gate)
        {
            if (!_readyFull)
            {
                return;
            }

            var (width, height) = _readySize;
            var pixels = _ready.AsSpan(0, width * height * 4);
            if (_texture is not { } texture || texture.Width != width || texture.Height != height)
            {
                _resources.SetRuntimeTexture(TextureId, null);
                _texture?.Dispose();
                _texture = _device.CreateTexture(width, height, pixels, SamplerState.LinearClamp, $"{Name} {width}x{height}");
                _resources.SetRuntimeTexture(TextureId, _texture); // first frame already in it: nothing to update
            }
            else
            {
                _device.UpdateTexture(texture, 0, 0, width, height, pixels);
            }

            _readyFull = false;
            FramesUploaded++;
        }
    }

    /// <summary>Forgets the video: the asset draws nothing again and the texture is freed. Graphics thread.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _readyFull = false;
        }

        _resources.SetRuntimeTexture(TextureId, null);
        _texture?.Dispose();
        _texture = null;
    }
}
