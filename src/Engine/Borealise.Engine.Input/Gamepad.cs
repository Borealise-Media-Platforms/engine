// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>
/// Buttons of a gamepad by where they are, named as on an Xbox one: <see cref="A"/> is the lower of the four on the right
/// (a cross on a PlayStation's), <see cref="B"/> the right one.
/// </summary>
public enum GamepadButton
{
    A,
    B,
    X,
    Y,
    LeftShoulder,
    RightShoulder,
    Back,
    Start,
    LeftStick,
    RightStick,
    DpadUp,
    DpadRight,
    DpadDown,
    DpadLeft,
}

/// <summary>What a gamepad reports at one moment, as a host reads it from the system. Sticks: +X right, +Y up; triggers 0 to 1.</summary>
/// <param name="Buttons">A bit per <see cref="GamepadButton"/>, by its value.</param>
public readonly record struct GamepadReading(Vector2 LeftStick, Vector2 RightStick, float LeftTrigger, float RightTrigger, uint Buttons)
{
    public static uint Bit(GamepadButton button) => 1u << (int)button;
}

/// <summary>How strongly a gamepad shakes, 0 to 1 for each motor, and for how many seconds more. All 0 is still.</summary>
public readonly record struct GamepadMotors(float Low, float High, float Seconds)
{
    /// <summary>
    /// Whether a host that told the gamepad <paramref name="told"/> some time ago (<paramref name="passed"/> seconds) has to tell it
    /// anew: another strength, or an end more than a frame or two away from the one it knows.
    /// </summary>
    public bool DiffersFrom(GamepadMotors told, float passed) => Low != told.Low || High != told.High || (Seconds > 0f && MathF.Abs(told.Seconds - passed - Seconds) > 0.05f);
}
