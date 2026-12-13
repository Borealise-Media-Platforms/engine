// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

using Borealise.Engine.Graphics;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.WatchTogether.Rendering;

/// <summary>
/// The scene's video surfaces, from the <c>watch</c> module: <see cref="Create"/> makes a texture a sprite or an image
/// draws (its <see cref="VideoSurface.Asset"/>), and the module uploads every surface's newest frame once a frame.
/// </summary>
public sealed class WatchVideos(Func<ResourceCache?> resources) : IDisposable
{
    private readonly List<VideoSurface> _surfaces = [];

    /// <summary>A surface named for the debuggers; null while no scene has a renderer yet.</summary>
    public VideoSurface? Create(string name = "Video")
    {
        if (resources() is not { } cache)
        {
            return null;
        }

        var surface = new VideoSurface(DeviceOf(cache) ?? throw new InvalidOperationException("The resources have no device."), cache, name);
        lock (_surfaces)
        {
            _surfaces.Add(surface);
        }

        return surface;
    }

    /// <summary>Uploads the waiting frame of every surface (graphics thread; called by the module each frame).</summary>
    public void Upload()
    {
        lock (_surfaces)
        {
            foreach (var surface in _surfaces)
            {
                surface.Upload();
            }
        }
    }

    /// <summary>A surface given back by its owner; it stops drawing and its texture is freed.</summary>
    public void Release(VideoSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        lock (_surfaces)
        {
            _surfaces.Remove(surface);
        }

        surface.Dispose();
    }

    public void Dispose()
    {
        lock (_surfaces)
        {
            _surfaces.ForEach(surface => surface.Dispose());
            _surfaces.Clear();
        }
    }

    private static IGraphicsDevice? DeviceOf(ResourceCache cache) => cache.Device;
}
