// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.World2D.Rendering;

/// <summary>The "world.2d" engine module: 2D components, the sprite pass, and the material-parameters scene service.</summary>
public sealed class World2DModule : IEngineModule, IRenderIntegration, ISceneIntegration
{
    private ResourceCache? _resources;

    public string Id => "world.2d";

    public void Register(ComponentRegistry components) => World2DComponents.Register(components);

    public IScenePass CreatePass(RenderServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _resources = services.Resources;
        return new SpriteScenePass(services);
    }

    /// <summary>Gives each scene an <see cref="IMaterialParameters"/> so gameplay can drive shader uniforms (null without a renderer).</summary>
    public void SceneLoaded(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (_resources is { } resources)
        {
            scene.SetService<IMaterialParameters>(new MaterialParameters(resources));
            scene.SetService<IPictureShapes>(new PictureShapes(resources));
        }
    }
}

internal sealed class PictureShapes(ResourceCache resources) : IPictureShapes
{
    public PictureShape? ShapeOf(AssetRef picture)
    {
        if (picture.IsNone)
        {
            return null;
        }

        var part = resources.GetSprite(picture);
        return part.Texture == resources.MissingTexture ? null : new PictureShape(part.Rect.Size / resources.Assets.GetTextureSettings(picture.Guid).PixelsPerUnit, part.Pivot);
    }
}

/// <summary>Forwards loose-uniform writes to the shared material in the resource cache.</summary>
internal sealed class MaterialParameters(ResourceCache resources) : IMaterialParameters
{
    public void SetFloat(AssetRef material, string name, float value) => resources.GetMaterial(material)?.SetFloat(name, value);
}
