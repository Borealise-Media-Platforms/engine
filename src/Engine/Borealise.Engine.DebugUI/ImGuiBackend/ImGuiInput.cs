// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using ImGuiNET;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Platform;

namespace Borealise.Engine.DebugUI.ImGuiBackend;

/// <summary>Feeds the engine's per-frame input edges into ImGui's event queue.</summary>
public static class ImGuiInput
{
    private static readonly (Key Key, ImGuiKey ImGui)[] KeyMap = BuildKeyMap();

    private static readonly (Key Left, Key Right, ImGuiKey Modifier)[] Modifiers =
    [
        (Key.ControlLeft, Key.ControlRight, ImGuiKey.ModCtrl), (Key.ShiftLeft, Key.ShiftRight, ImGuiKey.ModShift), (Key.AltLeft, Key.AltRight, ImGuiKey.ModAlt),
    ];

    /// <summary>Engine keys with no ImGui equivalent; expected to be empty.</summary>
    public static IEnumerable<Key> UnmappedKeys => Enum.GetValues<Key>().Where(k => k != Key.Unknown && KeyMap.All(m => m.Key != k));

    public static void NewFrame(IGameWindow window, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(window);
        NewFrame(window.Input, window.WindowWidth, window.WindowHeight, window.WindowWidth > 0 ? (float)window.FramebufferWidth / window.WindowWidth : 1f, deltaTime);
    }

    /// <summary>Feeds input for a view of <paramref name="width"/> × <paramref name="height"/> logical pixels (mouse coordinates relative to it).</summary>
    public static void NewFrame(InputState input, int width, int height, float framebufferScale, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(input);
        var io = ImGui.GetIO();
        io.DisplaySize = new System.Numerics.Vector2(width, height);
        io.DisplayFramebufferScale = new System.Numerics.Vector2(framebufferScale, framebufferScale);
        io.DeltaTime = MathF.Max(deltaTime, 1e-4f);

        io.AddMousePosEvent(input.MousePosition.X, input.MousePosition.Y);
        for (var i = 0; i < 3; i++)
        {
            var button = (MouseButton)i;
            if (input.WasMouseButtonPressed(button))
            {
                io.AddMouseButtonEvent(i, true);
            }

            if (input.WasMouseButtonReleased(button))
            {
                io.AddMouseButtonEvent(i, false);
            }
        }

        if (input.ScrollDelta != Vector2.Zero)
        {
            io.AddMouseWheelEvent(input.ScrollDelta.X, input.ScrollDelta.Y);
        }

        // Ctrl and the key of a quick shortcut can both be let go within one slow frame: the modifier counts as held for
        // the frame's keys, and is let go after them. ImGui spreads a press and release of one key over two frames itself.
        foreach (var (left, right, modifier) in Modifiers)
        {
            io.AddKeyEvent(modifier, WasHeld(input, left) || WasHeld(input, right));
        }

        foreach (var (key, imguiKey) in KeyMap)
        {
            if (input.WasKeyPressed(key))
            {
                io.AddKeyEvent(imguiKey, true);
            }

            if (input.WasKeyReleased(key))
            {
                io.AddKeyEvent(imguiKey, false);
            }
        }

        foreach (var (left, right, modifier) in Modifiers)
        {
            io.AddKeyEvent(modifier, input.IsKeyDown(left) || input.IsKeyDown(right));
        }

        foreach (var c in input.TextInput)
        {
            io.AddInputCharacter(c);
        }
    }

    private static bool WasHeld(InputState input, Key key) => input.IsKeyDown(key) || input.WasKeyPressed(key) || input.WasKeyReleased(key);

    private static (Key, ImGuiKey)[] BuildKeyMap()
    {
        var renames = new Dictionary<string, string>
        {
            ["Left"] = "LeftArrow",
            ["Right"] = "RightArrow",
            ["Up"] = "UpArrow",
            ["Down"] = "DownArrow",
            ["ShiftLeft"] = "LeftShift",
            ["ShiftRight"] = "RightShift",
            ["ControlLeft"] = "LeftCtrl",
            ["ControlRight"] = "RightCtrl",
            ["AltLeft"] = "LeftAlt",
            ["AltRight"] = "RightAlt",
            ["BackSlash"] = "Backslash",
        };

        var map = new List<(Key, ImGuiKey)>();
        foreach (var key in Enum.GetValues<Key>())
        {
            var name = key.ToString();
            name = renames.GetValueOrDefault(name) ?? (name.StartsWith("Number", StringComparison.Ordinal) ? "_" + name[^1] : name);
            if (key != Key.Unknown && Enum.TryParse<ImGuiKey>(name, out var imguiKey))
            {
                map.Add((key, imguiKey));
            }
        }

        return [.. map];
    }
}
