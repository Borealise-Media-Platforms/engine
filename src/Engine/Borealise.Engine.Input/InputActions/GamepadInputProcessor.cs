// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.InputActions;

/// <summary>
/// The gamepad: a control is a <see cref="GamepadButton"/> name ("A", "DpadUp"; 1 while held), "LeftX", "LeftY", "RightX",
/// "RightY" (-1 to 1, up and right positive), "LeftTrigger" or "RightTrigger" (0 to 1). A player of several reads the player's own.
/// </summary>
[InputProcessor("gamepad", Priority = 80)]
public sealed class GamepadInputProcessor : InputProcessor
{
    private const float Pushed = 0.6f; // far enough to mean it, when a control is chosen
    private static readonly string[] Analog = ["LeftX", "LeftY", "RightX", "RightY", "LeftTrigger", "RightTrigger"];
    private static readonly Dictionary<string, GamepadButton> Buttons = Enum.GetValues<GamepadButton>().ToDictionary(b => b.ToString(), StringComparer.Ordinal);
    private readonly HashSet<string> _held = []; // sticks and triggers that were pushed in the frame before, too

    public override string DisplayName => "Gamepad";

    public override IReadOnlyList<string> Controls { get; } = [.. Buttons.Keys, .. Analog];

    public override bool Accepts(string control) => Buttons.ContainsKey(control) || Analog.Contains(control, StringComparer.Ordinal);

    /// <summary>As on an Xbox gamepad.</summary>
    public override string NameOf(string control) => control switch
    {
        "LeftShoulder" => "LB",
        "RightShoulder" => "RB",
        "LeftTrigger" => "LT",
        "RightTrigger" => "RT",
        "LeftX" or "LeftY" => "Left stick",
        "RightX" or "RightY" => "Right stick",
        "LeftStick" => "Left stick press",
        "RightStick" => "Right stick press",
        "DpadUp" => "D-pad up",
        "DpadRight" => "D-pad right",
        "DpadDown" => "D-pad down",
        "DpadLeft" => "D-pad left",
        _ => control,
    };

    protected internal override PressedControl? Pressed(InputState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        PressedControl? found = null;
        foreach (var pad in state.Gamepads)
        {
            found ??= Buttons.Where(b => pad.RawPressed(b.Value)).Select(b => new PressedControl(b.Key)).FirstOrDefault();
        }

        foreach (var control in Analog)
        {
            var value = state.Gamepads.Select(p => Read(p.Unhidden, control)).MaxBy(MathF.Abs);
            if (MathF.Abs(value) < Pushed)
            {
                _held.Remove(control);
            }
            else if (_held.Add(control))
            {
                found ??= new PressedControl(control, MathF.Sign(value));
            }
        }

        return found;
    }

    /// <summary>What is pushed as a rebinding screen starts to wait is not its answer.</summary>
    internal void Forget(InputState state)
    {
        _held.Clear();
        Pressed(state);
    }

    protected internal override void Process(InputState state, InputFrame frame)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(frame);
        var pad = frame.Player is { } player ? state.Gamepads.ElementAtOrDefault(player.Gamepad ?? -1) : state.MainGamepad;
        if (pad is null)
        {
            return;
        }

        foreach (var binding in frame.BindingsOf(this))
        {
            frame.Feed(this, binding, Buttons.TryGetValue(binding.Control, out var button) ? (pad.IsDown(button) ? 1f : 0f)
                : binding.DeadZone is { } zone ? Read(pad.Raw, binding.Control, Math.Clamp(zone, 0f, 0.95f))
                : binding.Control switch
                {
                    "LeftX" => pad.LeftStick.X,
                    "LeftY" => pad.LeftStick.Y,
                    "RightX" => pad.RightStick.X,
                    "RightY" => pad.RightStick.Y,
                    "LeftTrigger" => pad.LeftTrigger,
                    "RightTrigger" => pad.RightTrigger,
                    _ => 0f,
                });
        }
    }

    private static float Read(GamepadReading pad, string control, float zone = 0f)
    {
        float Trigger(float at) => at > zone ? MathF.Min(1f, (at - zone) / (1f - zone)) : 0f;
        return control switch
        {
            "LeftX" => GamepadState.PastDeadZone(pad.LeftStick, zone).X,
            "LeftY" => GamepadState.PastDeadZone(pad.LeftStick, zone).Y,
            "RightX" => GamepadState.PastDeadZone(pad.RightStick, zone).X,
            "RightY" => GamepadState.PastDeadZone(pad.RightStick, zone).Y,
            "LeftTrigger" => Trigger(pad.LeftTrigger),
            "RightTrigger" => Trigger(pad.RightTrigger),
            _ => 0f,
        };
    }
}
