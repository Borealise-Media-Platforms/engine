// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>The screen the game is on, in window pixels with the origin at the top left, as the mouse and touches are.</summary>
public static class Screen
{
    private static (Vector2 Size, ScreenInsets Insets)? _shown;

    public static Vector2 Size => _shown?.Size ?? (Application.HasWindow ? new Vector2(Application.Window.Width, Application.Window.Height) : Vector2.Zero);

    /// <summary>
    /// Where nothing covers the picture: without a phone's camera, its round corners and the strip for gestures. The whole screen elsewhere.
    /// It changes when the phone is turned or unfolded. A layout stays in it with <c>KeepsToSafeArea</c> of its main panel.
    /// </summary>
    public static Rect SafeArea => (_shown?.Insets ?? (Application.HasWindow ? Application.Window.SafeInsets : default)).Inside(Size);

    /// <summary>For a host that shows the game in a part of its own window (the editor); null when it no longer does.</summary>
    public static void SetHost((Vector2 Size, ScreenInsets Insets)? shown) => _shown = shown;
}
