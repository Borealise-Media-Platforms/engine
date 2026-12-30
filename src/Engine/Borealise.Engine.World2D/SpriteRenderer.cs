// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>How a <see cref="SpriteRenderer"/> fills its size.</summary>
public enum SpriteDrawMode
{
    /// <summary>The whole picture is stretched.</summary>
    Simple,

    /// <summary>The border keeps its size, only what is inside is stretched: panels, platforms, speech bubbles.</summary>
    Sliced,

    /// <summary>The picture is repeated; a border stays at the edges and what is inside is repeated: ground, water, fences.</summary>
    Tiled,
}

/// <summary>Draws a texture as a quad at the GameObject's transform.</summary>
[ComponentId("Borealise.Engine.SpriteRenderer")]
public sealed class SpriteRenderer : Component, IFades
{
    /// <summary>A texture, or a picture cut out of one.</summary>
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
    [AssetType(AssetTypes.Texture, WholeOnly = true)]
    public AssetRef NormalMap { get; set; }

    /// <summary>Part of <see cref="Texture"/> to draw, in texels from its top-left; empty (zero size) draws all of it. Set by <see cref="SpriteAnimator"/>.</summary>
    [SerializeField]
    public Rect SourceRect { get; set; }

    /// <summary>With <see cref="SpriteDrawMode.Sliced"/> and <see cref="SpriteDrawMode.Tiled"/> a <see cref="SpriteEffect"/> on the object does nothing.</summary>
    [SerializeField]
    [Tooltip("Sliced: the border keeps its size. Tiled: the picture is repeated. With both a Sprite Effect on the object does nothing.")]
    public SpriteDrawMode DrawMode { get; set; }

    /// <summary>The frame that keeps its size, in texels: left, top, right, bottom. All 0: the picture's own, from the Sprite Cutter.</summary>
    [SerializeField]
    [ShowWhen(nameof(DrawMode), SpriteDrawMode.Sliced, SpriteDrawMode.Tiled)]
    public Vector4 Border { get; set; }

    /// <summary>How fast the repeated picture moves, in units a second: water, clouds, a conveyor belt.</summary>
    [SerializeField]
    [ShowWhen(nameof(DrawMode), SpriteDrawMode.Tiled)]
    public Vector2 Scroll { get; set; }

    /// <summary>The project's layer it is drawn on (<see cref="SortingLayers"/>): it decides before <see cref="SortingOrder"/>.</summary>
    [SerializeField]
    [SortingLayer]
    public int SortingLayer { get; set; }

    /// <summary>Higher values draw on top. Of equal ones the one made later.</summary>
    [SerializeField]
    public int SortingOrder { get; set; }

    /// <summary>On a layer sorted by Y: how far above the object's position the feet of the picture are (below: negative).</summary>
    [SerializeField]
    public float SortingOffset { get; set; }

    /// <summary>
    /// Shows another picture in its own proportions: <see cref="Texture"/>, and with it the size and the pivot the picture has. Setting only
    /// <see cref="Texture"/> keeps the size and the pivot there are.
    /// </summary>
    /// <returns>False when nothing is known of the picture (it is missing, or the game draws nothing): the size and the pivot stay.</returns>
    public bool ShowWholeOf(AssetRef picture)
    {
        (Texture, SourceRect) = (picture, default);
        if (GameObject.Scene.GetService<IPictureShapes>()?.ShapeOf(picture) is not { } shape)
        {
            return false;
        }

        (Size, Pivot) = (shape.Size, shape.Pivot);
        return true;
    }
}
