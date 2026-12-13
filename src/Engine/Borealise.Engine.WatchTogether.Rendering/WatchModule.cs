// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

using Borealise.Engine.Core.Timing;
using Borealise.Engine.ECS;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.WatchTogether.Rendering;

/// <summary>
/// The <c>watch</c> module: gives a scene a <see cref="WatchVideos"/> service (video textures from the graphics
/// resources, which only a render pass sees) and uploads their frames once a frame. Games create surfaces through the
/// service; the host owns the module and the passes.
/// </summary>
public sealed class WatchModule : IEngineModule, ISceneIntegration, IRenderIntegration
{
    private ResourceCache? _resources;
    private WatchVideos? _videos;

    public string Id => "watch";

    public void Register(ComponentRegistry components)
    {
    }

    public void SceneLoaded(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _videos ??= new WatchVideos(() => _resources);
        scene.SetService(_videos);
        if (scene.Systems.Get<UploadSystem>() is null)
        {
            scene.Systems.Add(new UploadSystem(_videos));
        }
    }

    public IScenePass CreatePass(RenderServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _resources = services.Resources;
        return new NoPass();
    }

    /// <summary>Moves the waiting frames to the GPU before the scene draws them.</summary>
    private sealed class UploadSystem(WatchVideos videos) : GameSystem
    {
        public override int Order => -1_000; // before anything draws a surface

        public override void Update(World world, FrameTime time) => videos.Upload();
    }

    /// <summary>A module without a pass of its own still gets the render services, through this empty one.</summary>
    private sealed class NoPass : IScenePass
    {
        public int Order => int.MaxValue;

        public void Draw(ScenePassContext context)
        {
        }

        public void Dispose()
        {
        }
    }
}
