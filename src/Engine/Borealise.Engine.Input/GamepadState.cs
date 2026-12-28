// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>
/// One gamepad: what it holds down now and what changed. Its sticks have their dead zone already. Reads as let go while the debug UI has
/// the input and while a rebinding screen waits for a key.
/// </summary>
public sealed class GamepadState
{
    /// <summary>Sticks rest a little off the middle; less than this is no input.</summary>
    public const float StickDeadZone = 0.2f;

    private static readonly int ButtonCount = Enum.GetValues<GamepadButton>().Length;

    private readonly InputState _owner;
    private readonly bool[] _down = new bool[ButtonCount];
    private readonly bool[] _pressed = new bool[ButtonCount];
    private readonly bool[] _released = new bool[ButtonCount];
    private readonly bool[] _pressedForStep = new bool[ButtonCount];
    private readonly bool[] _releasedForStep = new bool[ButtonCount];
    private GamepadReading _shaped;
    private GamepadReading _raw;

    internal GamepadState(InputState owner) => _owner = owner;

    public bool Connected { get; private set; }

    /// <summary>+X right, +Y up, length 0 to 1 past the dead zone.</summary>
    public Vector2 LeftStick => Hidden ? Vector2.Zero : _shaped.LeftStick;

    public Vector2 RightStick => Hidden ? Vector2.Zero : _shaped.RightStick;

    /// <summary>0 to 1.</summary>
    public float LeftTrigger => Hidden ? 0f : _shaped.LeftTrigger;

    public float RightTrigger => Hidden ? 0f : _shaped.RightTrigger;

    /// <summary>The reading as it came, without a dead zone.</summary>
    internal GamepadReading Raw => Hidden ? default : _raw;

    /// <summary>The same for a rebinding screen, which hides it from everybody else.</summary>
    internal GamepadReading Unhidden => _raw;

    /// <summary>Something of it is used now: a button, a trigger or a stick past its dead zone.</summary>
    internal bool InUse => _shaped != default;

    private bool Hidden => _owner.GamepadsHidden;

    public bool IsDown(GamepadButton button) => !Hidden && _down[(int)button];

    public bool WasPressed(GamepadButton button) => !Hidden && (_owner.InStep ? _pressedForStep : _pressed)[(int)button];

    public bool WasReleased(GamepadButton button) => !Hidden && (_owner.InStep ? _releasedForStep : _released)[(int)button];

    internal bool RawPressed(GamepadButton button) => _pressed[(int)button];

    internal void Set(GamepadReading reading, bool connected)
    {
        Connected = connected;
        _raw = reading;
        _shaped = reading with
        {
            LeftStick = PastDeadZone(reading.LeftStick, StickDeadZone), RightStick = PastDeadZone(reading.RightStick, StickDeadZone),
            LeftTrigger = Math.Clamp(reading.LeftTrigger, 0f, 1f), RightTrigger = Math.Clamp(reading.RightTrigger, 0f, 1f),
        };
        for (var i = 0; i < ButtonCount; i++)
        {
            InputState.Set(_down, _pressed, _released, i, (reading.Buttons & (1u << i)) != 0);
        }
    }

    internal static Vector2 PastDeadZone(Vector2 stick, float deadZone)
    {
        var length = stick.Magnitude;
        return !(length > deadZone) ? Vector2.Zero : stick / length * MathF.Min(1f, (length - deadZone) / (1f - deadZone));
    }

    internal void BeginFrame()
    {
        Array.Clear(_pressed);
        Array.Clear(_released);
    }

    internal void KeepForStep()
    {
        for (var i = 0; i < ButtonCount && !Hidden; i++)
        {
            _pressedForStep[i] |= _pressed[i];
            _releasedForStep[i] |= _released[i];
        }
    }

    internal void ForgetForSteps()
    {
        Array.Clear(_pressedForStep);
        Array.Clear(_releasedForStep);
    }
}
