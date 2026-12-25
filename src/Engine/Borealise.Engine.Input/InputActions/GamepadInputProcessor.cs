// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine.InputActions;

/// <summary>
/// The gamepad: a control is a <see cref="GamepadButton"/> name ("A", "DpadUp"; 1 while held), "LeftX", "LeftY", "RightX",
/// "RightY" (-1 to 1, up and right positive), "LeftTrigger" or "RightTrigger" (0 to 1).
/// </summary>
[InputProcessor("gamepad", Priority = 80)]
public sealed class GamepadInputProcessor : InputProcessor
{
    private static readonly string[] Analog = ["LeftX", "LeftY", "RightX", "RightY", "LeftTrigger", "RightTrigger"];
    private static readonly Dictionary<string, GamepadButton> Buttons = Enum.GetValues<GamepadButton>().ToDictionary(b => b.ToString(), StringComparer.Ordinal);

    private bool _present;

    public override string DisplayName => "Gamepad";

    public override bool Accepts(string control) => Buttons.ContainsKey(control) || Analog.Contains(control, StringComparer.Ordinal);

    protected internal override void Process(InputState state, InputFrame frame)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(frame);
        if (!state.GamepadConnected && !_present)
        {
            return;
        }

        _present = state.GamepadConnected;
        foreach (var binding in frame.BindingsOf(this))
        {
            frame.Feed(this, binding, Buttons.TryGetValue(binding.Control, out var button) ? (state.IsGamepadButtonDown(button) ? 1f : 0f) : binding.Control switch
            {
                "LeftX" => state.LeftStick.X,
                "LeftY" => state.LeftStick.Y,
                "RightX" => state.RightStick.X,
                "RightY" => state.RightStick.Y,
                "LeftTrigger" => state.LeftTrigger,
                "RightTrigger" => state.RightTrigger,
                _ => 0f,
            });
        }
    }
}
