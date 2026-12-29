// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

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
    private readonly bool[] _takenByUI = new bool[ButtonCount];
    private bool _stickTakenByUI;
    private GamepadReading _shaped;
    private GamepadReading _raw;
    private float _low;
    private float _high;
    private TimeSpan _until;

    internal GamepadState(InputState owner) => _owner = owner;

    public bool Connected { get; private set; }

    /// <summary>
    /// Shakes it for a while; a new call takes the place of the last. Nothing happens on one that cannot, and while
    /// <see cref="InputState.RumbleStrength"/> is 0.
    /// </summary>
    /// <param name="low">The heavy motor, 0 to 1: a hit, an engine.</param>
    /// <param name="high">The light, quick one, 0 to 1: a click, a coin.</param>
    /// <param name="seconds">At most <see cref="InputState.LongestRumble"/>.</param>
    public void Rumble(float low, float high, float seconds = 0.2f)
    {
        var shakes = seconds > 0f && (low > 0f || high > 0f);
        var pad = _owner.Real(this);
        (pad._low, pad._high) = shakes ? (Math.Clamp(low, 0f, 1f), Math.Clamp(high, 0f, 1f)) : (0f, 0f);
        pad._until = shakes ? _owner.Now() + TimeSpan.FromSeconds(Math.Min(seconds, InputState.LongestRumble)) : default;
    }

    public void StopRumble() => Rumble(0f, 0f, 0f);

    /// <summary>What its motors are to do now, for a host to hand on once a frame.</summary>
    public GamepadMotors Motors
    {
        get
        {
            var left = (float)(_until - _owner.Now()).TotalSeconds;
            var strength = _owner.RumbleStrength;
            return left > 0f && strength > 0f && (_low > 0f || _high > 0f) ? new GamepadMotors(_low * strength, _high * strength, left) : default;
        }
    }

    /// <summary>+X right, +Y up, length 0 to 1 past the dead zone.</summary>
    public Vector2 LeftStick => Hidden || _stickTakenByUI ? Vector2.Zero : _shaped.LeftStick;

    public Vector2 RightStick => Hidden ? Vector2.Zero : _shaped.RightStick;

    /// <summary>0 to 1.</summary>
    public float LeftTrigger => Hidden ? 0f : _shaped.LeftTrigger;

    public float RightTrigger => Hidden ? 0f : _shaped.RightTrigger;

    /// <summary>The reading as it came, without a dead zone.</summary>
    internal GamepadReading Raw => Hidden ? default : _stickTakenByUI ? _raw with { LeftStick = Vector2.Zero } : _raw;

    /// <summary>The same for a rebinding screen, which hides it from everybody else.</summary>
    internal GamepadReading Unhidden => _raw;

    /// <summary>Something of it is used now: a button, a trigger or a stick past its dead zone.</summary>
    internal bool InUse => _shaped != default;

    private bool Hidden => _owner.GamepadsHidden;

    private bool Visible(GamepadButton button) => !Hidden && !_takenByUI[(int)button];

    internal Vector2 RawLeftStick => _shaped.LeftStick;

    /// <param name="kind">0 down, 1 pressed.</param>
    internal bool RawButton(GamepadButton button, int kind) => (kind == 0 ? _down : _pressed)[(int)button];

    /// <summary>The game UI used it: the game reads it as let go until it is.</summary>
    internal void TakeForUI(GamepadButton button) => _takenByUI[(int)button] = true;

    /// <summary>The left stick moves the focus this frame, and nothing else.</summary>
    internal void TakeStickForUI() => _stickTakenByUI = true;

    public bool IsDown(GamepadButton button) => Visible(button) && _down[(int)button];

    public bool WasPressed(GamepadButton button) => Visible(button) && (_owner.InStep ? _pressedForStep : _pressed)[(int)button];

    public bool WasReleased(GamepadButton button) => Visible(button) && (_owner.InStep ? _releasedForStep : _released)[(int)button];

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
        _stickTakenByUI = false;
        for (var i = 0; i < ButtonCount; i++)
        {
            _takenByUI[i] &= _down[i];
        }
    }

    internal void KeepForStep()
    {
        for (var i = 0; i < ButtonCount && !Hidden; i++)
        {
            _pressedForStep[i] |= _pressed[i] && !_takenByUI[i];
            _releasedForStep[i] |= _released[i] && !_takenByUI[i];
        }
    }

    internal void ForgetForSteps()
    {
        Array.Clear(_pressedForStep);
        Array.Clear(_releasedForStep);
    }
}
