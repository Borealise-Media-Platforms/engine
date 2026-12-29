// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Graphics;

/// <summary>What an asset reference shows: a whole texture, or one picture cut out of it.</summary>
/// <param name="Rect">Its place in the texture, in texels from the top-left.</param>
/// <param name="Pivot">Where it is held: (0, 0) bottom-left, (0.5, 0.5) center.</param>
/// <param name="Border">The frame that keeps its size when it is stretched: left, top, right, bottom, in texels.</param>
/// <param name="IsWhole">Whether it is all of the texture.</param>
public readonly record struct TexturePart(Texture2D Texture, Rect Rect, Vector2 Pivot, Vector4 Border, bool IsWhole)
{
    public static TexturePart Whole(Texture2D texture)
    {
        ArgumentNullException.ThrowIfNull(texture);
        return new(texture, new Rect(0f, 0f, texture.Width, texture.Height), new Vector2(0.5f, 0.5f), default, IsWhole: true);
    }

    /// <summary>
    /// The rectangle to draw: <paramref name="inside"/>, counted from this picture's corner, or all of this picture when it is empty.
    /// Null: the whole texture.
    /// </summary>
    public Rect? Source(Rect inside) =>
        inside is { Width: > 0f, Height: > 0f } ? new Rect(Rect.X + inside.X, Rect.Y + inside.Y, inside.Width, inside.Height) : IsWhole ? null : Rect;
}
