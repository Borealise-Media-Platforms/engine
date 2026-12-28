// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>Draws a texture as a quad at the GameObject's transform.</summary>
[ComponentId("Borealise.Engine.SpriteRenderer")]
public sealed class SpriteRenderer : Component, IFades
{
    [SerializeField]
    [AssetType(AssetTypes.Texture)]
    public AssetRef Texture { get; set; }

    [SerializeField]
    public Color Color { get; set; } = Color.White;

    /// <summary>How much of it is there, 0 to 1: the color's fourth part.</summary>
    float IFades.Alpha { get => Color.A; set => Color = Color with { A = value }; }

    /// <summary>Size in world units before the transform's scale.</summary>
    [SerializeField]
    public Vector2 Size { get; set; } = Vector2.One;

    /// <summary>Normalized pivot: (0, 0) bottom-left, (0.5, 0.5) center.</summary>
    [SerializeField]
    public Vector2 Pivot { get; set; } = new(0.5f, 0.5f);

    [SerializeField]
    public bool FlipX { get; set; }

    [SerializeField]
    public bool FlipY { get; set; }

    /// <summary>Shader, blend mode and uniforms (<c>.brlsmat</c>); none uses the default sprite material.</summary>
    [SerializeField]
    [AssetType(AssetTypes.Material)]
    public AssetRef Material { get; set; }

    /// <summary>
    /// A picture of the same layout whose colors say which way each pixel faces (red right, green up, blue out): <see cref="Light2D"/>s then
    /// show its bumps.
    /// </summary>
    [SerializeField]
    [AssetType(AssetTypes.Texture)]
    public AssetRef NormalMap { get; set; }

    /// <summary>Part of the texture to draw, in texels from the image's top-left; empty (zero size) draws the whole texture. Set by <see cref="SpriteAnimator"/>.</summary>
    [SerializeField]
    public Rect SourceRect { get; set; }

    /// <summary>Higher values draw on top. Equal values have no guaranteed order.</summary>
    [SerializeField]
    public int SortingOrder { get; set; }
}
