// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.InputActions;

/// <summary>The keyboard: a control is a <see cref="Key"/> name ("W", "Escape"), 1 while held. Keys the UI took read as up.</summary>
[InputProcessor("keyboard", Priority = 100)]
public sealed class KeyboardInputProcessor : InputProcessor
{
    private readonly Dictionary<string, Key> _keys = new(StringComparer.Ordinal);
    private static readonly Key[] AllKeys = [.. Enum.GetValues<Key>().Where(k => k != Key.Unknown)];

    /// <summary>
    /// Any key pressed this frame that gameplay may see (not one the UI took): a rebinding screen waits for the next one.
    /// Keys are scanned only while someone listens.
    /// </summary>
    public event Action<Key>? KeyPressed;

    public override string DisplayName => "Keyboard";

    public override IReadOnlyList<string> Controls { get; } = [.. AllKeys.Select(k => k.ToString())];

    public override bool Required => true; // menus and chat need it

    public override bool Accepts(string control) => KeyOf(control) != Key.Unknown;

    protected internal override void Process(InputState state, InputFrame frame)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(frame);
        foreach (var binding in frame.BindingsOf(this))
        {
            frame.Feed(this, binding, state.IsKeyDown(KeyOf(binding.Control)) ? 1f : 0f);
        }

        if (frame.Player is null && KeyPressed is { } listeners && Array.Find(AllKeys, state.WasKeyPressed) is var pressed and not Key.Unknown)
        {
            ReceivedInput = true;
            listeners(pressed);
        }
    }

    public override string NameOf(string control) => control switch
    {
        "ShiftLeft" => "Left Shift",
        "ShiftRight" => "Right Shift",
        "ControlLeft" => "Left Ctrl",
        "ControlRight" => "Right Ctrl",
        "AltLeft" => "Left Alt",
        "AltRight" => "Right Alt",
        "PageUp" => "Page Up",
        "PageDown" => "Page Down",
        "Left" or "Right" or "Up" or "Down" => control + " arrow",
        "Escape" => "Esc",
        "Minus" => "-",
        "Equal" => "=",
        "Comma" => ",",
        "Period" => ".",
        "Slash" => "/",
        "Semicolon" => ";",
        "Apostrophe" => "'",
        "LeftBracket" => "[",
        "RightBracket" => "]",
        "BackSlash" => "\\",
        "GraveAccent" => "`",
        _ when control.StartsWith("Number", StringComparison.Ordinal) => control["Number".Length..],
        _ => control,
    };

    protected internal override PressedControl? Pressed(InputState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Array.Find(AllKeys, state.RawKeyPressed) is var key and not Key.Unknown ? new PressedControl(key.ToString()) : null;
    }

    private Key KeyOf(string control)
    {
        if (!_keys.TryGetValue(control, out var key))
        {
            _keys[control] = key = Enum.TryParse<Key>(control, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed) ? parsed : Key.Unknown;
        }

        return key;
    }
}
