// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>
/// The gamepads, up to <see cref="MaxGamepads"/>, and the one a game for a single player reads: the first that is connected, together
/// with the on-screen controls. The host hands their readings in once a frame.
/// </summary>
public sealed partial class InputState
{
    public const int MaxGamepads = 4;

    /// <inheritdoc cref="GamepadState.StickDeadZone"/>
    public const float StickDeadZone = GamepadState.StickDeadZone;

    /// <summary>Seconds one <see cref="GamepadState.Rumble"/> lasts at most.</summary>
    public const float LongestRumble = 5f;

    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly GamepadReading?[] _readings = new GamepadReading?[MaxGamepads];
    private readonly GamepadState[] _pads;
    private GamepadReading _onScreen;
    private int _first;

    public InputState()
    {
        _pads = [.. Enumerable.Range(0, MaxGamepads).Select(_ => new GamepadState(this))];
        MainGamepad = new GamepadState(this);
    }

    /// <summary>Every gamepad by its place, which it keeps while it is connected; places without one read as let go.</summary>
    public IReadOnlyList<GamepadState> Gamepads => _pads;

    /// <summary>The first connected gamepad and the on-screen controls as one.</summary>
    public GamepadState MainGamepad { get; }

    /// <summary>How strong every rumble is, 0 to 1: for a game's options, where 0 turns it off.</summary>
    public float RumbleStrength { get => _rumbleStrength; set => _rumbleStrength = float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f; }

    private float _rumbleStrength = 1f;

    /// <summary>The time rumbles end by; a game that is paused does not hold it.</summary>
    internal TimeSpan Now() => _clock.Elapsed;

    /// <summary>The one a call for <see cref="MainGamepad"/> is meant for.</summary>
    internal GamepadState Real(GamepadState pad) => ReferenceEquals(pad, MainGamepad) ? _pads[_first] : pad;

    public bool GamepadConnected => _readings[_first] is not null;

    /// <summary>The first gamepad's last reading; null without a gamepad.</summary>
    public GamepadReading? Gamepad => _readings[_first];

    /// <summary>The last readings by place, for a host that hands them on (the editor to the game it plays).</summary>
    public IReadOnlyList<GamepadReading?> GamepadReadings => _readings;

    /// <summary>The left stick, +Y up, length 0 to 1 past the dead zone.</summary>
    public Vector2 LeftStick => MainGamepad.LeftStick;

    public Vector2 RightStick => MainGamepad.RightStick;

    /// <summary>0 to 1.</summary>
    public float LeftTrigger => MainGamepad.LeftTrigger;

    public float RightTrigger => MainGamepad.RightTrigger;

    internal bool GamepadsHidden => _keyboardCaptured || Rebinding;

    public bool IsGamepadButtonDown(GamepadButton button) => MainGamepad.IsDown(button);

    public bool WasGamepadButtonPressed(GamepadButton button) => MainGamepad.WasPressed(button);

    public bool WasGamepadButtonReleased(GamepadButton button) => MainGamepad.WasReleased(button);

    /// <summary>The reading of a host with one gamepad, after <see cref="BeginFrame"/>; null without one, which releases all of it.</summary>
    public void SetGamepad(GamepadReading? reading) => SetGamepads([reading]);

    /// <summary>The host's readings for this frame by place, after <see cref="BeginFrame"/>; null, or none, where no gamepad is.</summary>
    public void SetGamepads(IReadOnlyList<GamepadReading?> readings)
    {
        ArgumentNullException.ThrowIfNull(readings);
        for (var i = 0; i < MaxGamepads; i++)
        {
            _readings[i] = i < readings.Count ? readings[i] : null;
            _pads[i].Set(_readings[i] ?? default, _readings[i] is not null);
        }

        if (_readings[_first] is null)
        {
            _first = Math.Max(0, Array.FindIndex(_readings, r => r is not null));
        }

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

    /// <summary>
    /// The game UI used this button of a gamepad (it pressed the focused element, or went back): the game reads it as let go until it is, so
    /// that the A that chose "Resume" does not also jump. The UI still sees it.
    /// </summary>
    public void TakeForUI(GamepadButton button)
    {
        foreach (var pad in _pads)
        {
            pad.TakeForUI(button);
        }

        MainGamepad.TakeForUI(button);
    }

    /// <summary>The left stick moves the game UI's focus: the game reads it as let go for this frame.</summary>
    public void TakeStickForUI()
    {
        foreach (var pad in _pads)
        {
            pad.TakeStickForUI();
        }

        MainGamepad.TakeStickForUI();
    }

    /// <summary>Any gamepad may steer a menu; the on-screen controls do not.</summary>
    internal bool RawPadButton(GamepadButton button, int kind) => Array.Exists(_pads, p => p.RawButton(button, kind));

    internal Vector2 RawPadStick => _pads.Select(p => p.RawLeftStick).MaxBy(s => s.Magnitude);

    private void CombinePads()
    {
        var real = _readings[_first] ?? default;
        MainGamepad.Set(new GamepadReading(Vector2.ClampMagnitude(real.LeftStick + _onScreen.LeftStick, 1f), Vector2.ClampMagnitude(real.RightStick + _onScreen.RightStick, 1f),
            real.LeftTrigger + _onScreen.LeftTrigger, real.RightTrigger + _onScreen.RightTrigger, real.Buttons | _onScreen.Buttons), GamepadConnected);
        _padUsed |= _pads.Any(p => p.InUse);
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
        foreach (var pad in _pads)
        {
            pad.BeginFrame();
        }

        MainGamepad.BeginFrame();
    }

    private void KeepGamepadsForStep()
    {
        foreach (var pad in _pads)
        {
            pad.KeepForStep();
        }

        MainGamepad.KeepForStep();
    }

    private void ForgetGamepadsForSteps()
    {
        foreach (var pad in _pads)
        {
            pad.ForgetForSteps();
        }

        MainGamepad.ForgetForSteps();
    }
}
