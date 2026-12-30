// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

public enum LightKind2D
{
    /// <summary>Shines all around.</summary>
    Point,

    /// <summary>A cone along the red arrow of the object: a torch, a lamp on a ceiling, headlights.</summary>
    Spot,
}

/// <summary>
/// A light. When a scene has any enabled light, it is lit: everything is multiplied by a light buffer that starts
/// at the ambient color (<see cref="GlobalLight2D"/>) and adds each light's color, which fades to nothing at <see cref="Radius"/>.
/// Things with a <see cref="ShadowCaster2D"/> stand in its way.
/// </summary>
[ComponentId("Borealise.Engine.Light2D")]
public sealed class Light2D : Component
{
    private float _radius = 5f;
    private float _core;
    private float _falloff = 2f;
    private float _angle = 60f;
    private float _softCone = 0.3f;
    private float _shadowStrength = 1f;
    private float _shadowSoftness = 0.25f;
    private float _height = 0.4f;

    [SerializeField]
    public LightKind2D Kind { get; set; }

    [SerializeField]
    public Color Color { get; set; } = Color.White;

    /// <summary>Brightness multiplier; light adds up and saturates at full brightness.</summary>
    [SerializeField]
    public float Intensity { get; set; } = 1f;

    /// <summary>Reach in world units (scaled by the transform).</summary>
    [SerializeField]
    public float Radius { get => _radius; set => _radius = Math.Max(0.01f, value); }

    /// <summary>How much of the radius is fully bright before it fades, 0 to 1.</summary>
    [SerializeField]
    public float Core { get => _core; set => _core = Math.Clamp(value, 0f, 0.99f); }

    /// <summary>How it fades: 1 evenly, 2 fast at first and then slowly, below 1 it stays bright until close to the edge.</summary>
    [SerializeField]
    public float Falloff { get => _falloff; set => _falloff = Math.Clamp(value, 0.1f, 8f); }

    /// <summary>A spot's whole cone in degrees.</summary>
    [SerializeField]
    public float Angle { get => _angle; set => _angle = Math.Clamp(value, 1f, 360f); }

    /// <summary>How much of a spot's cone fades to its sides: 0 a hard edge, 1 from the middle on.</summary>
    [SerializeField]
    public float SoftCone { get => _softCone; set => _softCone = Math.Clamp(value, 0f, 1f); }

    /// <summary>Whether <see cref="ShadowCaster2D"/>s stop it.</summary>
    [SerializeField]
    public bool Shadows { get; set; } = true;

    /// <summary>0 lets all light through what casts shadows, 1 none.</summary>
    [SerializeField]
    public float ShadowStrength { get => _shadowStrength; set => _shadowStrength = Math.Clamp(value, 0f, 1f); }

    /// <summary>How blurred the edges of shadows are, 0 to 1; the farther from the light, the wider.</summary>
    [SerializeField]
    public float ShadowSoftness { get => _shadowSoftness; set => _shadowSoftness = Math.Clamp(value, 0f, 1f); }

    /// <summary>
    /// How high above the picture it hangs, in parts of the radius: only for things with a normal map, whose bumps show more the
    /// lower it is.
    /// </summary>
    [SerializeField]
    public float Height { get => _height; set => _height = Math.Clamp(value, 0.02f, 4f); }

    /// <summary>Lights everything. Off, only from <see cref="FromLayer"/> and <see cref="FromOrder"/> to <see cref="ToLayer"/> and <see cref="ToOrder"/>.</summary>
    [SerializeField]
    public bool AllOrders { get; set; } = true;

    /// <summary>All of the layers from one to the other, whatever the sorting orders.</summary>
    [SerializeField]
    [ShowWhen(nameof(AllOrders), false)]
    public bool WholeLayers { get; set; }

    /// <summary>The layer of the lowest thing it lights, when not all.</summary>
    [SerializeField]
    [SortingLayer]
    [ShowWhen(nameof(AllOrders), false)]
    public int FromLayer { get; set; }

    /// <summary>The lowest sorting order on that layer.</summary>
    [SerializeField]
    [ShowWhen(nameof(AllOrders), false)]
    [ShowWhen(nameof(WholeLayers), false)]
    public int FromOrder { get; set; }

    /// <summary>The layer of the highest one.</summary>
    [SerializeField]
    [SortingLayer]
    [ShowWhen(nameof(AllOrders), false)]
    public int ToLayer { get; set; }

    /// <summary>The highest sorting order on that layer.</summary>
    [SerializeField]
    [ShowWhen(nameof(AllOrders), false)]
    [ShowWhen(nameof(WholeLayers), false)]
    public int ToOrder { get; set; }

    /// <summary>What it lights, as <see cref="SortingLayers.Place"/> counts.</summary>
    public (int From, int To) Reach => AllOrders ? (int.MinValue, int.MaxValue)
        : WholeLayers ? GameObject.Scene.SortingLayers.Between(FromLayer, ToLayer)
        : (GameObject.Scene.SortingLayers.Place(FromLayer, FromOrder), GameObject.Scene.SortingLayers.Place(ToLayer, ToOrder));

    /// <summary>Which way a spot shines: along the object's own X, so a mirrored object turns it round.</summary>
    public Vector2 Direction
    {
        get
        {
            var way = (Vector2)Transform.LocalToWorldMatrix.MultiplyVector(Vector3.Right);
            return way.SqrMagnitude > 1e-12f ? way.Normalized : Vector2.Right;
        }
    }

    /// <summary>The reach in the world.</summary>
    public float WorldRadius
    {
        get
        {
            var scale = Transform.LossyScale;
            return _radius * MathF.Max(MathF.Abs(scale.X), MathF.Abs(scale.Y));
        }
    }
}

/// <summary>
/// Ambient light of a lit scene: what unlit areas look like. Default when absent: dark blue-grey (0.15). Sorting orders that no global
/// light covers, when there is one, are not lit at all and keep their own colors: signs that glow, things in front.
/// </summary>
[ComponentId("Borealise.Engine.GlobalLight2D")]
public sealed class GlobalLight2D : Component
{
    [SerializeField]
    public Color Color { get; set; } = Color.White;

    [SerializeField]
    public float Intensity { get; set; } = 0.25f;

    /// <summary>For everything. Off, only from <see cref="FromLayer"/> and <see cref="FromOrder"/> to <see cref="ToLayer"/> and <see cref="ToOrder"/>.</summary>
    [SerializeField]
    public bool AllOrders { get; set; } = true;

    /// <summary>All of the layers from one to the other, whatever the sorting orders.</summary>
    [SerializeField]
    [ShowWhen(nameof(AllOrders), false)]
    public bool WholeLayers { get; set; }

    /// <summary>The layer of the lowest thing it lights, when not all.</summary>
    [SerializeField]
    [SortingLayer]
    [ShowWhen(nameof(AllOrders), false)]
    public int FromLayer { get; set; }

    /// <summary>The lowest sorting order on that layer.</summary>
    [SerializeField]
    [ShowWhen(nameof(AllOrders), false)]
    [ShowWhen(nameof(WholeLayers), false)]
    public int FromOrder { get; set; }

    /// <summary>The layer of the highest one.</summary>
    [SerializeField]
    [SortingLayer]
    [ShowWhen(nameof(AllOrders), false)]
    public int ToLayer { get; set; }

    /// <summary>The highest sorting order on that layer.</summary>
    [SerializeField]
    [ShowWhen(nameof(AllOrders), false)]
    [ShowWhen(nameof(WholeLayers), false)]
    public int ToOrder { get; set; }

    /// <summary>What it lights, as <see cref="SortingLayers.Place"/> counts.</summary>
    public (int From, int To) Reach => AllOrders ? (int.MinValue, int.MaxValue)
        : WholeLayers ? GameObject.Scene.SortingLayers.Between(FromLayer, ToLayer)
        : (GameObject.Scene.SortingLayers.Place(FromLayer, FromOrder), GameObject.Scene.SortingLayers.Place(ToLayer, ToOrder));
}

public enum LightQuality2D
{
    /// <summary><see cref="Low"/> where the processor draws the picture, <see cref="Medium"/> elsewhere.</summary>
    Auto,

    /// <summary>Lights without shadows and normal maps, in half the resolution.</summary>
    Off,

    /// <summary>In half the resolution, shadows of at most 8 lights with coarse edges, no normal maps.</summary>
    Low,

    /// <summary>Full resolution, shadows of up to 32 lights.</summary>
    Medium,

    /// <summary>The finest shadow edges, shadows of up to 64 lights.</summary>
    High,
}

/// <summary>How much work 2D lights may be, for all scenes: a choice for a game's options.</summary>
public static class Lighting2D
{
    public static LightQuality2D Quality { get; set; }
}
