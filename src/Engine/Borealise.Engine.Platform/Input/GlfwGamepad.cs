// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Silk.NET.GLFW;

namespace Borealise.Engine.Platform;

/// <summary>
/// Reads the gamepads GLFW knows the layout of (its built-in database holds the common ones), up to four. Asked once a frame on the
/// window's thread, after its events; new ones are looked for once a second only. Each keeps its place while it is connected.
/// </summary>
internal sealed class GlfwGamepad : IDisposable
{
    private const int Slots = 16, LookEvery = 60;

    // GLFW's order, with the guide button (the system's own) in the middle
    private static readonly GamepadButton?[] Order =
    [
        GamepadButton.A, GamepadButton.B, GamepadButton.X, GamepadButton.Y, GamepadButton.LeftShoulder, GamepadButton.RightShoulder, GamepadButton.Back, GamepadButton.Start, null,
        GamepadButton.LeftStick, GamepadButton.RightStick, GamepadButton.DpadUp, GamepadButton.DpadRight, GamepadButton.DpadDown, GamepadButton.DpadLeft,
    ];

    private readonly int[] _slots = [.. Enumerable.Repeat(-1, InputState.MaxGamepads)];
    private readonly GamepadReading?[] _readings = new GamepadReading?[InputState.MaxGamepads];
    private readonly Glfw _glfw;
    private readonly DesktopRumble _rumble;
    private readonly GamepadRumbler _rumbler;
    private int _look;

    public GlfwGamepad(Glfw glfw)
    {
        (_glfw, _rumble) = (glfw, new DesktopRumble(glfw));
        _rumbler = new GamepadRumbler((place, motors) =>
        {
            if (_slots[place] >= 0)
            {
                _rumble.Tell(_slots[place], motors);
            }
        });
    }

    /// <summary>Shakes them as the game wants, after its frame.</summary>
    public void Rumble(InputState input) => _rumbler.Frame(input);

    /// <summary>Stops them.</summary>
    public void Dispose()
    {
        _rumbler.Stop();
        _rumble.Dispose();
    }

    /// <summary>The readings by place; the same list every frame.</summary>
    public IReadOnlyList<GamepadReading?> Read()
    {
        for (var place = 0; place < _slots.Length; place++)
        {
            _readings[place] = _slots[place] >= 0 ? Read(_slots[place]) : null;
            if (_readings[place] is null)
            {
                _slots[place] = -1;
            }
        }

        if (_look-- > 0)
        {
            return _readings;
        }

        _look = LookEvery;
        for (var slot = 0; slot < Slots; slot++)
        {
            var place = Array.IndexOf(_slots, -1);
            if (place >= 0 && !_slots.Contains(slot) && Read(slot) is { } found)
            {
                (_slots[place], _readings[place]) = (slot, found);
            }
        }

        return _readings;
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
        if (!_glfw.JoystickIsGamepad(slot) || !_glfw.GetGamepadState(slot, out var state))
        {
            return null;
        }

        return Convert(new ReadOnlySpan<byte>(state.Buttons, Order.Length), new ReadOnlySpan<float>(state.Axes, 6));
    }
}
