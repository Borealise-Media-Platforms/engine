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

        if (KeyPressed is { } listeners && Array.Find(AllKeys, state.WasKeyPressed) is var pressed and not Key.Unknown)
        {
            ReceivedInput = true;
            listeners(pressed);
        }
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
