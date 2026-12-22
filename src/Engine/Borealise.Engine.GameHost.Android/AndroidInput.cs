// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Android.Views;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Platform;

namespace Borealise.Engine.GameHost;

/// <summary>
/// Android input as the game's mouse and keyboard: the first finger is the left mouse button at its position (in
/// density-independent pixels, as the window is), keys of a
/// hardware keyboard (or the emulator's) map to <see cref="Key"/>, and Back is Escape. Events arrive on the UI thread
/// and are handed to the game thread, which applies them before each frame (<see cref="Drain"/>).
/// </summary>
internal sealed class AndroidInput
{
    private static readonly Dictionary<Keycode, Key> Keys = BuildKeys();
    private readonly HostInputEvents _queue = new();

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
                if (_queue.Finger is { } moved && e.FindPointerIndex(moved) is >= 0 and var at)
                {
                    _queue.FingerMoved(moved, At(e, at));
                }

                return true;
            case MotionEventActions.Up or MotionEventActions.PointerUp:
                _queue.FingerUp(e.GetPointerId(index), At(e, index));
                return true;
            case MotionEventActions.Cancel:
                if (_queue.Finger is { } held)
                {
                    _queue.FingerUp(held, new Vector2(-10_000f, -10_000f)); // the system took the gesture: let go beside everything, so nothing is clicked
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

    public void Type(string text) => _queue.Type(text);

    public void Press(Key key) => _queue.Press(key);

    /// <summary>Game thread: hands the window the next frame's input.</summary>
    public void Drain(HostedWindow window) => _queue.Drain(window.Post);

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
