// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Silk.NET.GLFW;

namespace Borealise.Engine.Platform;

/// <summary>
/// Reads the first gamepad GLFW knows the layout of (its built-in database holds the common ones). Asked once a frame on the
/// window's thread, after its events; without one, the other slots are looked at once a second only.
/// </summary>
internal sealed class GlfwGamepad(Glfw glfw)
{
    private const int Slots = 16, LookEvery = 60;

    // GLFW's order, with the guide button (the system's own) in the middle
    private static readonly GamepadButton?[] Order =
    [
        GamepadButton.A, GamepadButton.B, GamepadButton.X, GamepadButton.Y, GamepadButton.LeftShoulder, GamepadButton.RightShoulder, GamepadButton.Back, GamepadButton.Start, null,
        GamepadButton.LeftStick, GamepadButton.RightStick, GamepadButton.DpadUp, GamepadButton.DpadRight, GamepadButton.DpadDown, GamepadButton.DpadLeft,
    ];

    private int _slot = -1;
    private int _look;

    public GamepadReading? Read()
    {
        if (_slot >= 0 && Read(_slot) is { } reading)
        {
            return reading;
        }

        _slot = -1;
        if (_look-- > 0)
        {
            return null;
        }

        _look = LookEvery;
        for (var slot = 0; slot < Slots; slot++)
        {
            if (Read(slot) is { } found)
            {
                _slot = slot;
                return found;
            }
        }

        return null;
    }

    /// <summary>GLFW's values as the engine has them: its sticks point down for +Y and its triggers rest at -1.</summary>
    internal static GamepadReading Convert(ReadOnlySpan<byte> buttons, ReadOnlySpan<float> axes)
    {
        var mask = 0u;
        for (var i = 0; i < Order.Length; i++)
        {
            if (buttons[i] != 0 && Order[i] is { } button)
            {
                mask |= GamepadReading.Bit(button);
            }
        }

        return new GamepadReading(new Vector2(axes[0], -axes[1]), new Vector2(axes[2], -axes[3]), (axes[4] + 1f) / 2f, (axes[5] + 1f) / 2f, mask);
    }

    private unsafe GamepadReading? Read(int slot)
    {
        if (!glfw.JoystickIsGamepad(slot) || !glfw.GetGamepadState(slot, out var state))
        {
            return null;
        }

        return Convert(new ReadOnlySpan<byte>(state.Buttons, Order.Length), new ReadOnlySpan<float>(state.Axes, 6));
    }
}
