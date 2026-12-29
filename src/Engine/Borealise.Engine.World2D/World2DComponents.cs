// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Scenes;

namespace Borealise.Engine;

/// <summary>The components of the 2D world (module world.2d).</summary>
public static class World2DComponents
{
    public static ComponentRegistry Register(ComponentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return registry.Register<SpriteRenderer>().Register<SpriteAnimator>().Register<SpriteAnimatorController>().Register<Tilemap>().Register<Light2D>().Register<GlobalLight2D>().Register<PostProcess2D>()
            .Register<CameraFollow2D>().Register<CameraZone2D>().Register<Parallax2D>().Register<SpriteEffect>().Register<MapObject>()
            .Register<ShadowCaster2D>().Register<Minimap2D>().Register<MinimapMarker2D>().Register<SortingGroup2D>();
    }
}
