// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine.InputActions;

/// <summary>
/// One of several players at one computer (<see cref="InputManager.Player"/>): the same actions, driven only by the devices that are
/// this player's. The first starts with keyboard, mouse, touch and gamepad 0, the next ones with the gamepad of their number.
/// </summary>
public sealed class InputPlayer
{
    private readonly InputManager _manager;
    private readonly Dictionary<string, InputAction> _actions = new(StringComparer.Ordinal);

    internal InputPlayer(InputManager manager, int index)
    {
        (_manager, Index, Gamepad, UsesKeyboard) = (manager, index, index, index == 0);
        Frame = manager.FrameFor(_actions, this);
    }

    public int Index { get; }

    /// <summary>The place of this player's gamepad (<see cref="InputState.Gamepads"/>); null for none.</summary>
    public int? Gamepad { get; set; }

    /// <summary>Keyboard, mouse, touch and the game's own sources are this player's.</summary>
    public bool UsesKeyboard { get; set; }

    /// <summary>Shakes this player's gamepad, when they have one: <see cref="GamepadState.Rumble"/>.</summary>
    public void Rumble(float low, float high, float seconds = 0.2f)
    {
        if (Gamepad is { } place && _manager.State?.Gamepads is { } pads && place >= 0 && place < pads.Count)
        {
            pads[place].Rumble(low, high, seconds);
        }
    }

    /// <summary>This player's state of an action.</summary>
    /// <exception cref="KeyNotFoundException">There is no such action.</exception>
    public InputAction this[string id]
    {
        get
        {
            if (!_actions.TryGetValue(id, out var action))
            {
                _actions[id] = action = new InputAction(id, _manager[id].Kind);
                action.Reset(); // held already is no press
            }

            return action;
        }
    }

    internal InputFrame Frame { get; }

    internal IEnumerable<InputAction> Actions => _actions.Values;
}
