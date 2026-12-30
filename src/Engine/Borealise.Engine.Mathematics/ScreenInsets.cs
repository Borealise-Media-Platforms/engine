// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Mathematics;

/// <summary>What a phone takes from the edges of its screen: a camera in it, round corners, the strip for gestures. In window pixels.</summary>
public readonly record struct ScreenInsets(float Left, float Top, float Right, float Bottom)
{
    /// <summary>What is left of a screen, its origin at the top left. Never less than nothing.</summary>
    public Rect Inside(Vector2 size)
    {
        var (x, y) = (Math.Clamp(Left, 0f, size.X), Math.Clamp(Top, 0f, size.Y));
        return new Rect(x, y, Math.Max(0f, size.X - x - Math.Max(0f, Right)), Math.Max(0f, size.Y - y - Math.Max(0f, Bottom)));
    }
}
