// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>A color as a picker has it: hue (0 to 1 around the wheel), saturation and value. A picker keeps these, because black and grey have no hue to read back.</summary>
public readonly record struct Hsv(float Hue, float Saturation, float Value)
{
    /// <param name="was">What the picker showed: its hue and saturation stay where the color has none of its own.</param>
    public static Hsv From(Color color, Hsv was = default)
    {
        var (max, min) = (MathF.Max(color.R, MathF.Max(color.G, color.B)), MathF.Min(color.R, MathF.Min(color.G, color.B)));
        var spread = max - min;
        if (max <= 0f)
        {
            return was with { Value = 0f };
        }

        if (spread <= 0f)
        {
            return new Hsv(was.Hue, 0f, max);
        }

        var hue = max == color.R ? (color.G - color.B) / spread : max == color.G ? 2f + ((color.B - color.R) / spread) : 4f + ((color.R - color.G) / spread);
        return new Hsv(((hue / 6f) + 1f) % 1f, spread / max, max);
    }

    public Color ToColor(float alpha = 1f)
    {
        var hsv = this;
        float Channel(float n)
        {
            var k = (n + (hsv.Hue * 6f)) % 6f;
            return hsv.Value * (1f - (hsv.Saturation * MathF.Max(0f, MathF.Min(MathF.Min(k, 4f - k), 1f))));
        }

        return new Color(Channel(5f), Channel(3f), Channel(1f), alpha);
    }
}
