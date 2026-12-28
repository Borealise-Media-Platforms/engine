// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine;

/// <summary>
/// Puts an object, and everything under it, on a layer that cameras can leave out or show alone (<see cref="Camera.HiddenLayers"/>,
/// <see cref="Camera.OnlyLayers"/>): signs only for the map, a picture only for the second player. The nearest one up the tree counts.
/// </summary>
[ComponentId("Borealise.Engine.ViewLayer")]
public sealed class ViewLayer : Component
{
    private string _layer = "Map";

    /// <summary>Any name; cameras name the same. Capital letters do not matter.</summary>
    [SerializeField]
    public string Layer { get => _layer; set => _layer = value ?? ""; }
}

/// <summary>The cameras of a scene as they are drawn, and what each of them leaves out.</summary>
public static class SceneCameras
{
    /// <summary>
    /// The cameras that draw on the screen, the lowest first. Of cameras that fill the whole screen with their background only the
    /// last is there, for it covers the others; with the same <see cref="Camera.Order"/> the first one stays, as if it were alone.
    /// </summary>
    public static List<Camera> OnScreen(Scene scene)
    {
        var cameras = Active(scene, picture: false);
        if (cameras.Count < 2)
        {
            return cameras;
        }

        var cover = -1;
        for (var i = 0; i < cameras.Count; i++)
        {
            if (cameras[i].Covers && (cover < 0 || cameras[i].Order > cameras[cover].Order))
            {
                cover = i;
            }
        }

        if (cover < 0)
        {
            return cameras;
        }

        var bottom = cameras[cover];
        return [bottom, .. cameras.Where(c => c != bottom && !c.Covers && c.Order >= bottom.Order)];
    }

    /// <summary>The cameras that draw into a <see cref="Camera.Picture"/>.</summary>
    public static List<Camera> OnPictures(Scene scene) => Active(scene, picture: true);

    /// <summary>What the camera does not show because of layers; null when it shows everything.</summary>
    public static Func<GameObject, bool>? Shows(Camera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        if (camera.HiddenLayers.Count == 0 && camera.OnlyLayers.Count == 0)
        {
            return null;
        }

        var layers = new Dictionary<Transform, string>();
        foreach (var layer in camera.GameObject.Scene.World.Pool<ViewLayer>().Components)
        {
            if (layer.Enabled)
            {
                layers[layer.Transform] = layer.Layer;
            }
        }

        bool Has(List<string> names, string? layer) => layer is not null && names.Exists(n => string.Equals(n, layer, StringComparison.OrdinalIgnoreCase));
        return thing =>
        {
            string? layer = null;
            for (var at = layers.Count == 0 ? null : thing.Transform; at is not null; at = at.Parent)
            {
                if (layers.TryGetValue(at, out layer))
                {
                    break;
                }
            }

            return !Has(camera.HiddenLayers, layer) && (camera.OnlyLayers.Count == 0 || Has(camera.OnlyLayers, layer));
        };
    }

    /// <summary>
    /// What scripts call the main camera: the one whose picture fills the screen; without one the lowest of those that share it, and
    /// only then one that draws into a picture.
    /// </summary>
    internal static Camera? Main(Scene scene)
    {
        static (int, int) Rank(Camera camera) => !camera.Picture.IsNone ? (2, camera.Order) : camera.Covers ? (0, -camera.Order) : (1, camera.Order);
        Camera? main = null;
        var tie = false;
        foreach (var camera in scene.World.Pool<Camera>().Components)
        {
            if (!camera.IsActiveAndEnabled)
            {
                continue;
            }

            var than = main is null ? -1 : Rank(camera).CompareTo(Rank(main));
            tie = than == 0 || (tie && than > 0);
            main = than < 0 ? camera : main;
        }

        // The pool does not keep creation order.
        return !tie ? main : scene.GameObjects.Select(g => g.GetComponent<Camera>()).First(c => c is { IsActiveAndEnabled: true } && Rank(c) == Rank(main!));
    }

    private static List<Camera> Active(Scene scene, bool picture)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var cameras = new List<Camera>();
        foreach (var camera in scene.World.Pool<Camera>().Components)
        {
            if (camera.IsActiveAndEnabled && camera.Picture.IsNone != picture)
            {
                cameras.Add(camera);
            }
        }

        if (cameras.Count < 2)
        {
            return cameras;
        }

        // Equals stay in the order their objects were created, which the pool does not keep.
        var found = cameras.ToHashSet();
        return [.. scene.GameObjects.Select(g => g.GetComponent<Camera>()).OfType<Camera>().Where(found.Contains).OrderBy(c => c.Order)];
    }
}
