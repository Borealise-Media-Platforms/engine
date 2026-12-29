// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Android.Views;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Platform;

namespace Borealise.Engine.GameHost;

/// <summary>
/// Android input as the game's mouse and keyboard: the first finger is the left mouse button at its position (in
/// density-independent pixels, as the window is), keys of a
/// hardware keyboard (or the emulator's) map to <see cref="Key"/>, Back is Escape, and gamepads are gamepads. Events arrive on the UI thread
/// and are handed to the game thread, which applies them before each frame (<see cref="Drain"/>).
/// </summary>
internal sealed class AndroidInput
{
    private static readonly Dictionary<Keycode, Key> Keys = BuildKeys();
    private readonly HostInputEvents _queue = new();
    private readonly HostGamepads _pads = new();
    private readonly GamepadRumbler _rumbler;
    private int _look;

    public AndroidInput() => _rumbler = new GamepadRumbler(Shake);

    /// <summary>Screen pixels per density-independent pixel: touch positions are divided by it to match the window.</summary>
    public float Density { get; set; } = 1f;

    public bool OnTouch(MotionEvent e)
    {
        var index = e.ActionIndex;
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down or MotionEventActions.PointerDown:
                _queue.FingerDown(e.GetPointerId(index), At(e, index));
                return true;
            case MotionEventActions.Move:
                for (var i = 0; i < e.PointerCount; i++)
                {
                    _queue.FingerMoved(e.GetPointerId(i), At(e, i));
                }

                return true;
            case MotionEventActions.Up or MotionEventActions.PointerUp:
                _queue.FingerUp(e.GetPointerId(index), At(e, index));
                return true;
            case MotionEventActions.Cancel:
                for (var i = 0; i < e.PointerCount; i++)
                {
                    _queue.FingerUp(e.GetPointerId(i), new Vector2(-10_000f, -10_000f)); // the system took the gesture: let go beside everything, so nothing is clicked
                }

                return true;
            default:
                return false;
        }
    }

    /// <summary>A key event; false when the game has no use for it (volume and the like stay the system's).</summary>
    public bool OnKey(KeyEvent e)
    {
#pragma warning disable CA1422 // how some keyboards still send letters no key has (ż, emoji)
        if (e.Action == KeyEventActions.Multiple && e.KeyCode == Keycode.Unknown && e.Characters is { Length: > 0 } characters)
        {
            _queue.Type(characters);
            return true;
        }
#pragma warning restore CA1422

        var down = e.Action == KeyEventActions.Down;
        if (!down && e.Action != KeyEventActions.Up)
        {
            return false;
        }

        if (OnPadKey(e, down))
        {
            return true;
        }

        var key = e.KeyCode == Keycode.Back ? Key.Escape : Keys.GetValueOrDefault(e.KeyCode);
        var character = down ? e.UnicodeChar : 0;
        if (key == Key.Unknown && character == 0)
        {
            return false;
        }

        if (key != Key.Unknown)
        {
            if (down)
            {
                _queue.KeyDown(key);
            }
            else
            {
                _queue.KeyUp(key);
            }
        }

        if (character is > 0 and < 0x10000)
        {
            _queue.Type(((char)character).ToString());
        }

        return true;
    }

    /// <summary>The sticks, triggers and D-pad of a gamepad; false for the movement of anything else.</summary>
    public bool OnMotion(MotionEvent e)
    {
        if (!e.IsFromSource(InputSourceType.Joystick) || e.ActionMasked != MotionEventActions.Move)
        {
            return false;
        }

        // Up is minus here. A trigger is one of two axes, by the gamepad.
        _pads.Axes(e.DeviceId, new Vector2(e.GetAxisValue(Axis.X), -e.GetAxisValue(Axis.Y)), new Vector2(e.GetAxisValue(Axis.Z), -e.GetAxisValue(Axis.Rz)),
            Math.Max(e.GetAxisValue(Axis.Ltrigger), e.GetAxisValue(Axis.Brake)), Math.Max(e.GetAxisValue(Axis.Rtrigger), e.GetAxisValue(Axis.Gas)),
            new Vector2(e.GetAxisValue(Axis.HatX), -e.GetAxisValue(Axis.HatY)));
        return true;
    }

    /// <summary>The game is not in front: what gamepads hold would stay held.</summary>
    public void ReleasePads() => _pads.Release();

    /// <summary>Game thread, after a frame: the gamepads shake as the game wants.</summary>
    public void Rumble(InputState input) => _rumbler.Frame(input);

    private bool OnPadKey(KeyEvent e, bool down)
    {
        if (e.KeyCode is Keycode.ButtonL2 or Keycode.ButtonR2)
        {
            _pads.Trigger(e.DeviceId, e.KeyCode == Keycode.ButtonL2, down);
            return true;
        }

        // The D-pad's keys are the arrows of a keyboard, too.
        if (PadButton(e.KeyCode) is not { } button || (button >= GamepadButton.DpadUp && e.Device?.SupportsSource(InputSourceType.Gamepad) != true))
        {
            return false;
        }

        _pads.Button(e.DeviceId, button, down);
        return true;
    }

    private static GamepadButton? PadButton(Keycode key) => key switch
    {
        Keycode.ButtonA => GamepadButton.A,
        Keycode.ButtonB => GamepadButton.B,
        Keycode.ButtonX => GamepadButton.X,
        Keycode.ButtonY => GamepadButton.Y,
        Keycode.ButtonL1 => GamepadButton.LeftShoulder,
        Keycode.ButtonR1 => GamepadButton.RightShoulder,
        Keycode.ButtonSelect => GamepadButton.Back,
        Keycode.ButtonStart => GamepadButton.Start,
        Keycode.ButtonThumbl => GamepadButton.LeftStick,
        Keycode.ButtonThumbr => GamepadButton.RightStick,
        Keycode.DpadUp => GamepadButton.DpadUp,
        Keycode.DpadRight => GamepadButton.DpadRight,
        Keycode.DpadDown => GamepadButton.DpadDown,
        Keycode.DpadLeft => GamepadButton.DpadLeft,
        _ => null,
    };

    private void Shake(int place, GamepadMotors motors)
    {
        using var device = _pads.DeviceAt(place) is { } id ? Android.Views.InputDevice.GetDevice(id) : null;
#pragma warning disable CA1422 // the vibrator manager of Android 12 has both motors, but this one is on all of them
        using var vibrator = device?.Vibrator;
#pragma warning restore CA1422
        if (vibrator is not { HasVibrator: true })
        {
            return;
        }

        var strength = Math.Max(motors.Low, motors.High);
        if (strength <= 0f)
        {
            vibrator.Cancel();
            return;
        }

        var amplitude = vibrator.HasAmplitudeControl ? Math.Clamp((int)(strength * 255f), 1, 255) : Android.OS.VibrationEffect.DefaultAmplitude;
        using var effect = Android.OS.VibrationEffect.CreateOneShot(Math.Max(1L, (long)(motors.Seconds * 1000f)), amplitude);
        vibrator.Vibrate(effect);
    }

    public void Type(string text) => _queue.Type(text);

    public void Press(Key key) => _queue.Press(key);

    /// <summary>Game thread: hands the window the next frame's input.</summary>
    public void Drain(HostedWindow window)
    {
        _queue.Drain(window.Post);
        if (_look-- <= 0)
        {
            _look = 60;
            _pads.Keep(id =>
            {
                using var device = Android.Views.InputDevice.GetDevice(id);
                return device is not null;
            });
        }

        var readings = _pads.Read();
        window.Post(input => input.SetGamepads(readings));
    }

    private Vector2 At(MotionEvent e, int index) => new Vector2(e.GetX(index), e.GetY(index)) / Density;

    private static Dictionary<Keycode, Key> BuildKeys()
    {
        var keys = new Dictionary<Keycode, Key>
        {
            [Keycode.Space] = Key.Space, [Keycode.Enter] = Key.Enter, [Keycode.Escape] = Key.Escape, [Keycode.Tab] = Key.Tab,
            [Keycode.Del] = Key.Backspace, [Keycode.ForwardDel] = Key.Delete, [Keycode.Insert] = Key.Insert,
            [Keycode.MoveHome] = Key.Home, [Keycode.MoveEnd] = Key.End, [Keycode.PageUp] = Key.PageUp, [Keycode.PageDown] = Key.PageDown,
            [Keycode.DpadLeft] = Key.Left, [Keycode.DpadRight] = Key.Right, [Keycode.DpadUp] = Key.Up, [Keycode.DpadDown] = Key.Down,
            [Keycode.ShiftLeft] = Key.ShiftLeft, [Keycode.ShiftRight] = Key.ShiftRight, [Keycode.CtrlLeft] = Key.ControlLeft,
            [Keycode.CtrlRight] = Key.ControlRight, [Keycode.AltLeft] = Key.AltLeft, [Keycode.AltRight] = Key.AltRight,
            [Keycode.Minus] = Key.Minus, [Keycode.Equals] = Key.Equal, [Keycode.Comma] = Key.Comma, [Keycode.Period] = Key.Period,
            [Keycode.Slash] = Key.Slash, [Keycode.Semicolon] = Key.Semicolon, [Keycode.Apostrophe] = Key.Apostrophe,
            [Keycode.LeftBracket] = Key.LeftBracket, [Keycode.RightBracket] = Key.RightBracket, [Keycode.Backslash] = Key.BackSlash,
            [Keycode.Grave] = Key.GraveAccent,
        };
        for (var i = 0; i < 26; i++)
        {
            keys[Keycode.A + i] = Key.A + i;
        }

        for (var i = 0; i < 10; i++)
        {
            keys[Keycode.Num0 + i] = Key.Number0 + i;
        }

        for (var i = 0; i < 12; i++)
        {
            keys[Keycode.F1 + i] = Key.F1 + i;
        }

        return keys;
    }
}
