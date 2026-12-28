// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>The gamepad: one, the first that is connected. The host hands its reading in once a frame.</summary>
public sealed partial class InputState
{
    /// <summary>Sticks rest a little off the middle; less than this is no input.</summary>
    public const float StickDeadZone = 0.2f;

    private static readonly int PadButtonCount = Enum.GetValues<GamepadButton>().Length;

    private readonly bool[] _padDown = new bool[PadButtonCount];
    private readonly bool[] _padPressed = new bool[PadButtonCount];
    private readonly bool[] _padReleased = new bool[PadButtonCount];
    private GamepadReading _pad, _real, _onScreen;

    public bool GamepadConnected { get; private set; }

    /// <summary>The last reading, for a host that hands it on (the editor to the game it plays); null without a gamepad.</summary>
    public GamepadReading? Gamepad { get; private set; }

    /// <summary>The left stick, +Y up, length 0 to 1 past the dead zone.</summary>
    public Vector2 LeftStick => _keyboardCaptured ? Vector2.Zero : _pad.LeftStick;

    public Vector2 RightStick => _keyboardCaptured ? Vector2.Zero : _pad.RightStick;

    /// <summary>0 to 1.</summary>
    public float LeftTrigger => _keyboardCaptured ? 0f : _pad.LeftTrigger;

    public float RightTrigger => _keyboardCaptured ? 0f : _pad.RightTrigger;

    public bool IsGamepadButtonDown(GamepadButton button) => !_keyboardCaptured && _padDown[(int)button];

    public bool WasGamepadButtonPressed(GamepadButton button) => !_keyboardCaptured && Edges(_padPressed, _padPressedForStep)[(int)button];

    public bool WasGamepadButtonReleased(GamepadButton button) => !_keyboardCaptured && Edges(_padReleased, _padReleasedForStep)[(int)button];

    /// <summary>The host's reading for this frame, after <see cref="BeginFrame"/>; null without a gamepad, which releases all of it.</summary>
    public void SetGamepad(GamepadReading? reading)
    {
        (GamepadConnected, Gamepad) = (reading is not null, reading);
        _real = reading ?? default;
        CombinePads();
    }

    /// <summary>What on-screen controls hold down, as a gamepad beside the real one; before the scripts of a frame.</summary>
    public void SetScreenGamepad(GamepadReading reading)
    {
        if (reading != _onScreen)
        {
            _onScreen = reading;
            CombinePads();
        }
    }

    private void CombinePads()
    {
        var pad = new GamepadReading(Vector2.ClampMagnitude(_real.LeftStick + _onScreen.LeftStick, 1f), Vector2.ClampMagnitude(_real.RightStick + _onScreen.RightStick, 1f),
            _real.LeftTrigger + _onScreen.LeftTrigger, _real.RightTrigger + _onScreen.RightTrigger, _real.Buttons | _onScreen.Buttons);
        _pad = pad with { LeftStick = PastDeadZone(pad.LeftStick), RightStick = PastDeadZone(pad.RightStick), LeftTrigger = Math.Clamp(pad.LeftTrigger, 0f, 1f), RightTrigger = Math.Clamp(pad.RightTrigger, 0f, 1f) };
        for (var i = 0; i < PadButtonCount; i++)
        {
            Set(_padDown, _padPressed, _padReleased, i, (pad.Buttons & (1u << i)) != 0);
        }
    }

    private static Vector2 PastDeadZone(Vector2 stick)
    {
        var length = stick.Magnitude;
        return !(length > StickDeadZone) ? Vector2.Zero : stick / length * MathF.Min(1f, (length - StickDeadZone) / (1f - StickDeadZone));
    }

    /// <summary>What the gamepad adds to a built-in axis: the left stick, and the D-pad as full tilt.</summary>
    private float PadAxis(string name)
    {
        var (stick, less, more) = name.Equals("Horizontal", StringComparison.OrdinalIgnoreCase) ? (LeftStick.X, GamepadButton.DpadLeft, GamepadButton.DpadRight)
            : name.Equals("Vertical", StringComparison.OrdinalIgnoreCase) ? (LeftStick.Y, GamepadButton.DpadDown, GamepadButton.DpadUp)
            : (0f, default, default);
        return stick + (more == less ? 0f : (IsGamepadButtonDown(more) ? 1f : 0f) - (IsGamepadButtonDown(less) ? 1f : 0f));
    }

    private void BeginGamepadFrame()
    {
        Array.Clear(_padPressed);
        Array.Clear(_padReleased);
    }
}
