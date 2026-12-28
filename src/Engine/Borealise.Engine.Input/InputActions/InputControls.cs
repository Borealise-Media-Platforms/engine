// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine.InputActions;

/// <summary>The engine's own devices and their controls, for lists and names without a running game.</summary>
public static class InputControls
{
    private static readonly HashSet<string> Analog = new(StringComparer.Ordinal)
    {
        "LeftX", "LeftY", "RightX", "RightY", "LeftTrigger", "RightTrigger", "DeltaX", "DeltaY", "ScrollX", "ScrollY", "DragX", "DragY",
    };

    private static readonly Dictionary<string, InputProcessor> BuiltIn = new(StringComparer.Ordinal)
    {
        ["keyboard"] = new KeyboardInputProcessor(), ["mouse"] = new MouseInputProcessor(), ["gamepad"] = new GamepadInputProcessor(), ["touch"] = new TouchInputProcessor(),
    };

    public static IReadOnlyList<string> Devices { get; } = [.. BuiltIn.Keys];

    /// <summary>Whether a device's controls are known here: the engine's are, those of the game's own sources are not.</summary>
    public static bool Knows(string device) => BuiltIn.ContainsKey(device);

    public static string NameOfDevice(string device) => BuiltIn.TryGetValue(device, out var found) ? found.DisplayName : device;

    public static IReadOnlyList<string> Of(string device) => BuiltIn.TryGetValue(device, out var found) ? found.Controls : [];

    public static bool Accepts(string device, string control) => !BuiltIn.TryGetValue(device, out var found) || found.Accepts(control);

    /// <summary>"Left Shift" for the keyboard's "ShiftLeft".</summary>
    public static string NameOf(string device, string control) => BuiltIn.TryGetValue(device, out var found) ? found.NameOf(control) : control;

    /// <summary>A stick, a trigger, the wheel or a movement: it has more than on and off.</summary>
    public static bool IsAnalog(string control) => Analog.Contains(control);

    /// <summary>The device kind a hint is for.</summary>
    internal static InputDevice DeviceOf(string processor) => processor switch
    {
        "gamepad" => InputDevice.Gamepad,
        "touch" => InputDevice.Touch,
        _ => InputDevice.KeyboardAndMouse,
    };
}
