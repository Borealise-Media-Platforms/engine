// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>
/// Per-frame keyboard, mouse and gamepad state fed by the platform backend. "Pressed" and "Released" are edges
/// for the current frame; a press and release inside one frame reports both edges.
/// </summary>
public sealed partial class InputState
{
    private static readonly int KeyCount = Enum.GetValues<Key>().Length;
    private static readonly int ButtonCount = Enum.GetValues<MouseButton>().Length;

    private readonly bool[] _keyDown = new bool[KeyCount];
    private readonly bool[] _keyPressed = new bool[KeyCount];
    private readonly bool[] _keyReleased = new bool[KeyCount];
    private readonly bool[] _buttonDown = new bool[ButtonCount];
    private readonly bool[] _buttonPressed = new bool[ButtonCount];
    private readonly bool[] _buttonReleased = new bool[ButtonCount];
    private readonly Dictionary<string, InputAxis> _axes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Horizontal"] = new InputAxis([Key.A, Key.Left], [Key.D, Key.Right]),
        ["Vertical"] = new InputAxis([Key.S, Key.Down], [Key.W, Key.Up]),
    };

    private readonly bool[] _keySuppressed = new bool[KeyCount];
    private readonly bool[] _keyTakenByUI = new bool[KeyCount];
    private readonly System.Text.StringBuilder _text = new();
    private Vector2 _previousMousePosition;
    private Vector2 _moved;
    private bool _pointerNeeded;
    private bool _pointerWasNeeded;
    private bool _keyboardCaptured;
    private bool _mouseCaptured;
    private bool _uiKeyboard;
    private bool _uiMouse;

    /// <summary>Cursor position in window pixels, origin top-left.</summary>
    public Vector2 MousePosition { get; private set; }

    /// <summary>
    /// The left button's last press came from a finger, not a mouse: always on Android, and in a browser for a touch
    /// screen (the host reports touches as the left button). Games show touch-only controls by it.
    /// </summary>
    public bool PointerIsTouch { get; set; }

    /// <summary>
    /// The device's main pointer is a finger (a phone or tablet), set by the host: Android always, a browser by the
    /// <c>(pointer: coarse)</c> media query. Unlike <see cref="PointerIsTouch"/> it is known before the first touch.
    /// </summary>
    public bool TouchScreen { get; set; }

    /// <summary>Mouse movement since the previous frame, also while the cursor is hidden and held (<see cref="MouseLocked"/>).</summary>
    public Vector2 MouseDelta => MousePosition - _previousMousePosition + _moved;

    /// <summary>
    /// The game wants the cursor hidden and held in place, so that the mouse turns a view without leaving the window. The window does it
    /// (<see cref="MouseIsHeld"/>); a browser only after a click, and Escape ends it there.
    /// </summary>
    public bool MouseLocked { get; set; }

    /// <summary>Whether the window has to hold the cursor now: the game wants it and nothing on the screen needs a pointer this frame.</summary>
    public bool MouseIsHeld => MouseLocked && !_pointerNeeded;

    /// <summary>Wheel movement this frame; positive Y is away from the user.</summary>
    public Vector2 ScrollDelta => MouseHidden ? Vector2.Zero : _scroll;

    /// <summary>Characters typed this frame (layout- and IME-aware), for text fields.</summary>
    public string TextInput => KeyboardHidden ? "" : _text.ToString();

    /// <summary>True while the debug UI or the game UI owns the keyboard: gameplay key queries read as released.</summary>
    public bool KeyboardCaptured => KeyboardHidden;

    /// <summary>
    /// A focused game UI text field takes typing this frame (<see cref="CaptureForUI"/>). Hosts without a keyboard
    /// (Android) show an on-screen one while it is true.
    /// </summary>
    public bool TextEntry => _uiKeyboard;

    /// <summary>The focused text field's name (its placeholder), for hosts that mirror it in a native field (the web's).</summary>
    public string TextEntryName { get; private set; } = "";

    /// <summary>The focused text field hides what is typed.</summary>
    public bool TextEntryPassword { get; private set; }

    /// <summary>The game UI names the focused text field this frame (<see cref="TextEntryName"/>). Cleared by <see cref="BeginFrame"/>.</summary>
    public void DescribeTextEntry(string name, bool password, Rect bounds = default) => (TextEntryName, TextEntryPassword, TextEntryBounds) = (name ?? "", password, bounds);

    /// <summary>Where the focused text field is, in window pixels, for hosts whose on-screen keyboard covers part of the window.</summary>
    public Rect TextEntryBounds { get; private set; }

    /// <summary>True while the debug UI or the game UI owns the mouse: button and wheel queries read as idle (the position stays visible).</summary>
    public bool MouseCaptured => MouseHidden;

    /// <summary>
    /// Input as the game UI sees it: everything except what the debug UI (drawn above it) captured. The game UI captures
    /// with <see cref="CaptureForUI"/>, which hides input from gameplay only.
    /// </summary>
    public InputView ForUI => new(this);

    internal bool DebugKeyboardCaptured => _keyboardCaptured || Rebinding;

    internal bool DebugMouseCaptured => _mouseCaptured || Rebinding;

    internal Vector2 RawScroll => _scroll;

    internal string RawText => _text.ToString();

    private bool KeyboardHidden => _keyboardCaptured || _uiKeyboard || Rebinding;

    private bool MouseHidden => _mouseCaptured || _uiMouse || Rebinding;

    private Vector2 _scroll;

    public bool IsKeyDown(Key key) => Visible(key) && _keyDown[(int)key];

    public bool WasKeyPressed(Key key) => Visible(key) && Edges(_keyPressed, _keyPressedForStep)[(int)key];

    public bool WasKeyReleased(Key key) => Visible(key) && Edges(_keyReleased, _keyReleasedForStep)[(int)key];

    public bool IsMouseButtonDown(MouseButton button) => !MouseHidden && _buttonDown[(int)button];

    public bool WasMouseButtonPressed(MouseButton button) => !MouseHidden && Edges(_buttonPressed, _buttonPressedForStep)[(int)button];

    public bool WasMouseButtonReleased(MouseButton button) => !MouseHidden && Edges(_buttonReleased, _buttonReleasedForStep)[(int)button];

    /// <summary>
    /// The game UI takes the keyboard (a focused text field) and/or the mouse (the cursor is over UI) from gameplay for
    /// this frame. Cleared by <see cref="BeginFrame"/>: the UI decides again every frame.
    /// </summary>
    public void CaptureForUI(bool keyboard, bool mouse) => (_uiKeyboard, _uiMouse) = (_uiKeyboard || keyboard, _uiMouse || mouse);

    /// <summary>
    /// The game UI used this key press (a dialog closed on Escape, a focused field let go of focus, Enter clicked a
    /// button): gameplay reads it as released until it is let go, so one press never acts twice. The UI still sees it.
    /// </summary>
    public void TakeForUI(Key key)
    {
        if (key != Key.Unknown)
        {
            _keyTakenByUI[(int)key] = true;
        }
    }

    /// <summary>
    /// Hides keyboard and/or mouse from gameplay until <see cref="ReleaseCapture"/> (used by the runtime debug UI while it
    /// has focus). The debug UI reads input after releasing the capture at the start of its frame.
    /// </summary>
    public void Capture(bool keyboard, bool mouse) => (_keyboardCaptured, _mouseCaptured) = (keyboard, mouse);

    public void ReleaseCapture() => (_keyboardCaptured, _mouseCaptured) = (false, false);

    internal bool RawKeyDown(Key key) => !_keySuppressed[(int)key] && _keyDown[(int)key];

    internal bool RawKeyPressed(Key key) => !_keySuppressed[(int)key] && _keyPressed[(int)key];

    /// <param name="kind">0 down, 1 pressed, 2 released.</param>
    internal bool RawButton(MouseButton button, int kind) => (kind == 0 ? _buttonDown : kind == 1 ? _buttonPressed : _buttonReleased)[(int)button];

    /// <summary>Hides one key from gameplay until it is released (debug shortcuts).</summary>
    public void Suppress(Key key)
    {
        if (key != Key.Unknown)
        {
            _keySuppressed[(int)key] = true;
        }
    }

    private bool Visible(Key key) => !KeyboardHidden && !_keySuppressed[(int)key] && !_keyTakenByUI[(int)key];

    /// <summary>Axis value in [-1, 1]. Built-in axes: "Horizontal" (A/D, arrows) and "Vertical" (S/W, arrows), both also the gamepad's left stick and D-pad.</summary>
    /// <exception cref="KeyNotFoundException">No axis with this name is defined.</exception>
    public float GetAxis(string name)
    {
        if (!_axes.TryGetValue(name, out var axis))
        {
            throw new KeyNotFoundException($"Input axis '{name}' is not defined. Defined axes: {string.Join(", ", _axes.Keys)}.");
        }

        var value = 0f;
        if (axis.Negative.Any(IsKeyDown))
        {
            value -= 1f;
        }

        if (axis.Positive.Any(IsKeyDown))
        {
            value += 1f;
        }

        return Math.Clamp(value + PadAxis(name), -1f, 1f);
    }

    public void DefineAxis(string name, InputAxis axis)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(axis);
        _axes[name] = axis;
    }

    /// <summary>Clears per-frame edges. The host calls this before pumping window events.</summary>
    public void BeginFrame()
    {
        KeepForStep();
        _stepped = false;
        Array.Clear(_keyPressed);
        Array.Clear(_keyReleased);
        Array.Clear(_buttonPressed);
        Array.Clear(_buttonReleased);
        BeginGamepadFrame();
        BeginDeviceFrame();
        BeginTouchFrame();
        _scroll = Vector2.Zero;
        _text.Clear();
        (_uiKeyboard, _uiMouse) = (false, false);
        (TextEntryName, TextEntryPassword, TextEntryBounds) = ("", false, default);
        for (var i = 0; i < _keySuppressed.Length; i++)
        {
            _keySuppressed[i] &= _keyDown[i]; // a suppressed key stays hidden until released
            _keyTakenByUI[i] &= _keyDown[i];
        }

        _previousMousePosition = MousePosition;
        _moved = Vector2.Zero;
        (_pointerWasNeeded, _pointerNeeded) = (_pointerNeeded, false);
    }

    public void SetKey(Key key, bool down)
    {
        if (key == Key.Unknown)
        {
            return;
        }

        _keysUsed |= down;
        Set(_keyDown, _keyPressed, _keyReleased, (int)key, down);
    }

    public void SetMouseButton(MouseButton button, bool down)
    {
        _keysUsed |= down;
        Set(_buttonDown, _buttonPressed, _buttonReleased, (int)button, down);
    }

    public void SetMousePosition(Vector2 position)
    {
        _keysUsed |= position != MousePosition;
        MousePosition = position;
    }

    /// <summary>The mouse moved while its cursor is held: the host reports how far, the position stays.</summary>
    public void AddMouseMove(Vector2 delta)
    {
        _keysUsed |= delta != Vector2.Zero;
        _moved += delta;
    }

    /// <summary>Something on the screen asks the player now, or did in the last frame (<see cref="NeedPointer"/>): characters and cameras wait.</summary>
    public bool PointerNeeded => _pointerNeeded || _pointerWasNeeded;

    /// <summary>Something on the screen is to be clicked in this frame: the cursor is there in spite of <see cref="MouseLocked"/>.</summary>
    public void NeedPointer() => _pointerNeeded = true;

    public void AddScroll(Vector2 delta) => _scroll += delta;

    public void AddText(char character) => _text.Append(character);

    /// <summary>Releases everything held, e.g. when the window loses focus and key-up events will never arrive.</summary>
    public void ReleaseAll()
    {
        for (var i = 0; i < _keyDown.Length; i++)
        {
            Set(_keyDown, _keyPressed, _keyReleased, i, false);
        }

        for (var i = 0; i < _buttonDown.Length; i++)
        {
            Set(_buttonDown, _buttonPressed, _buttonReleased, i, false);
        }

        foreach (var pad in _pads)
        {
            pad.StopRumble();
        }

        SetGamepads([.. _readings.Select(r => r is null ? r : default(GamepadReading))]);
        SetScreenGamepad(default);
        ReleaseTouches();
    }

    internal static void Set(bool[] down, bool[] pressed, bool[] released, int index, bool isDown)
    {
        if (down[index] == isDown)
        {
            return; // Key repeat or duplicate event.
        }

        down[index] = isDown;
        (isDown ? pressed : released)[index] = true;
    }
}

/// <summary>Keys that drive an axis towards -1 and +1.</summary>
public sealed record InputAxis(IReadOnlyList<Key> Negative, IReadOnlyList<Key> Positive);

/// <summary>Input seen by the game UI: hidden only by the debug UI's capture, not by the game UI's own.</summary>
public readonly struct InputView(InputState state)
{
    public Vector2 MousePosition => state.MousePosition;

    public bool PointerIsTouch => state.PointerIsTouch;

    public bool KeyboardAvailable => !state.DebugKeyboardCaptured;

    public bool MouseAvailable => !state.DebugMouseCaptured;

    public Vector2 ScrollDelta => MouseAvailable ? state.RawScroll : Vector2.Zero;

    public string TextInput => KeyboardAvailable ? state.RawText : "";

    public bool IsKeyDown(Key key) => KeyboardAvailable && state.RawKeyDown(key);

    public bool WasKeyPressed(Key key) => KeyboardAvailable && state.RawKeyPressed(key);

    public bool IsMouseButtonDown(MouseButton button) => MouseAvailable && state.RawButton(button, 0);

    public bool WasMouseButtonPressed(MouseButton button) => MouseAvailable && state.RawButton(button, 1);

    public bool WasMouseButtonReleased(MouseButton button) => MouseAvailable && state.RawButton(button, 2);

    /// <summary>The left stick of whichever gamepad pushes it most, past the dead zone; +Y up.</summary>
    public Vector2 LeftStick => KeyboardAvailable ? state.RawPadStick : Vector2.Zero;

    /// <summary>A button of any gamepad.</summary>
    public bool IsGamepadButtonDown(GamepadButton button) => KeyboardAvailable && state.RawPadButton(button, 0);

    public bool WasGamepadButtonPressed(GamepadButton button) => KeyboardAvailable && state.RawPadButton(button, 1);

    /// <inheritdoc cref="InputState.LastDevice"/>
    public InputDevice LastDevice => state.LastDevice;
}