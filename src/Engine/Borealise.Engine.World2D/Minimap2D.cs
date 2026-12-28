// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>
/// Makes the camera on this object the camera of a map: it goes with <see cref="Target"/> and shows the
/// <see cref="MinimapMarker2D"/>s, which no other camera does. Give the camera a corner of the screen (<see cref="Camera.Viewport"/>) or a
/// <see cref="Camera.Picture"/>; its size says how much of the level is on the map.
/// </summary>
[ComponentId("Borealise.Engine.Minimap2D")]
public sealed class Minimap2D : Component
{
    /// <summary>What stays in the middle; without one the camera stays where it is, for a map of the whole level.</summary>
    [SerializeField]
    public GameObject? Target { get; set; }

    /// <summary>Turns the map with the target, whose own up is then always up.</summary>
    [SerializeField]
    public bool TurnsWithTarget { get; set; }

    /// <summary>Multiplies the size of all markers.</summary>
    [SerializeField]
    public float MarkerSize { get; set; } = 1f;

    /// <summary>Shows the level as it is without lights: a map in the dark is of no use.</summary>
    [SerializeField]
    public bool Unlit { get; set; } = true;

    public override void LateUpdate()
    {
        if (Target is { IsDestroyed: false } target)
        {
            Transform.Position = new Vector3(target.Transform.Position.X, target.Transform.Position.Y, Transform.Position.Z);
            if (TurnsWithTarget)
            {
                Transform.Rotation = Quaternion.Euler(0f, 0f, target.Transform.Rotation2D);
            }
        }
    }
}

/// <summary>A sign on the maps of <see cref="Minimap2D"/> cameras, at the place of this object, equally large however much the map shows.</summary>
[ComponentId("Borealise.Engine.MinimapMarker2D")]
public sealed class MinimapMarker2D : Component
{
    private float _size = 0.06f;

    /// <summary>None is a plain square.</summary>
    [SerializeField]
    [AssetType(AssetTypes.Texture)]
    public AssetRef Texture { get; set; }

    [SerializeField]
    public Color Color { get; set; } = Color.White;

    /// <summary>In parts of the map's height.</summary>
    [SerializeField]
    public float Size { get => _size; set => _size = Math.Clamp(value, 0.001f, 1f); }

    /// <summary>Turns with the object: an arrow that shows where somebody looks.</summary>
    [SerializeField]
    public bool Turns { get; set; }

    /// <summary>Stays at the edge of the map when its object is farther away: a goal to go to.</summary>
    [SerializeField]
    public bool KeepOnMap { get; set; }

    /// <summary>Higher ones are drawn over lower ones.</summary>
    [SerializeField]
    public int Order { get; set; }
}
