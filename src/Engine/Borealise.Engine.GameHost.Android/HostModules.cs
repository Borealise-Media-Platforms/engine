// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-02.

using Borealise.Engine.Scenes;

namespace Borealise.Engine.GameHost;

/// <summary>The 2D modules, for development builds; an export compiles its game's list instead (ModuleBootstrap).</summary>
internal static class HostModules
{
    public static IReadOnlyList<IEngineModule> Create(Microsoft.Extensions.Logging.ILogger logger) =>
    [
        new World2D.Rendering.World2DModule(),
        new AudioModule(Audio.OpenAL.OpenALAudioDevice.Create, logger),
        new ScriptingModule(),
        new UI.UIModule(),
        new Physics2DModule(),
        new Particles.ParticlesModule(),
        new Particles2D.Particles2DModule(),
        new NetworkingModule(),
    ];
}
