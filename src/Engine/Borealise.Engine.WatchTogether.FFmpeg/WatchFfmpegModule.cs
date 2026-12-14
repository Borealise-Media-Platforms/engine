// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

using Borealise.Engine.Scenes;
using Borealise.Engine.WatchTogether.Rendering;

namespace Borealise.Engine.WatchTogether.FFmpeg;

/// <summary>
/// The <c>watch.ffmpeg</c> module: registers FFmpeg as one of the scene's decoders. The libraries decide — a build
/// without them (Android, the browser, a desktop missing <c>Dependencies/Native/FFmpeg</c>) has the module and plays
/// nothing through it.
/// </summary>
public sealed class WatchFfmpegModule : IEngineModule, ISceneIntegration
{
    private readonly FfmpegMediaBackend _backend = new();

    public string Id => "watch.ffmpeg";

    public void Register(ComponentRegistry components)
    {
    }

    public void SceneLoaded(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        scene.GetService<WatchVideos>()?.Register(_backend);
    }
}
