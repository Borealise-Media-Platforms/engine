// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using ImGuiNET;
using Borealise.Engine.DebugUI.ImGuiBackend;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Panels;

/// <summary>
/// The mouse and keys as the Scene view reads them, whoever hosts it: the ImGui window (its canvas item) or the shell,
/// where the view fills the engine's surface and the window's input is the view's. <see cref="Mouse"/> is relative to
/// the view's top-left corner.
/// </summary>
internal readonly record struct SceneViewInput(
    Vector2 Mouse,
    Vector2 MouseDelta,
    float Wheel,
    bool Hovered,
    bool Focused,
    bool Typing,
    bool Ctrl,
    bool Shift,
    bool Alt,
    float DeltaTime,
    Func<Key, bool> IsKeyDown,
    Func<MouseButton, bool> IsDown,
    Func<MouseButton, bool> WasPressed,
    Func<MouseButton, bool> IsDragging,
    Func<Key, bool> WasKeyPressed)
{
    /// <summary>From ImGui, after the view's canvas item (dragging counts only for a press that started on it).</summary>
    public static SceneViewInput FromImGui(Vector2 origin, bool hovered, bool focused)
    {
        var io = ImGui.GetIO();
        var active = ImGui.IsItemActive();
        return new SceneViewInput(
            io.MousePos.ToEngine() - origin,
            new Vector2(io.MouseDelta.X, io.MouseDelta.Y),
            io.MouseWheel,
            hovered,
            focused,
            io.WantTextInput,
            io.KeyCtrl,
            io.KeyShift,
            io.KeyAlt,
            io.DeltaTime,
            k => ImGuiKeyOf(k) is { } key && ImGui.IsKeyDown(key),
            b => ImGui.IsMouseDown(ImGuiButton(b)),
            b => ImGui.IsMouseClicked(ImGuiButton(b)),
            b => active && ImGui.IsMouseDragging(ImGuiButton(b)),
            k => ImGuiKeyOf(k) is { } key && ImGui.IsKeyPressed(key, false));
    }

    /// <summary>From the window, whose surface the view fills (the shell's Scene tab).</summary>
    public static SceneViewInput FromWindow(InputState input, bool focused, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(input);
        return new SceneViewInput(
            input.MousePosition,
            input.MouseDelta,
            input.ScrollDelta.Y,
            Hovered: true, // the shell sends the pointer only while it is over the surface
            focused,
            Typing: false,
            input.IsKeyDown(Key.ControlLeft) || input.IsKeyDown(Key.ControlRight),
            input.IsKeyDown(Key.ShiftLeft) || input.IsKeyDown(Key.ShiftRight),
            input.IsKeyDown(Key.AltLeft) || input.IsKeyDown(Key.AltRight),
            deltaTime,
            k => focused && input.IsKeyDown(k),
            input.IsMouseButtonDown,
            input.WasMouseButtonPressed,
            input.IsMouseButtonDown,
            k => focused && input.WasKeyPressed(k));
    }

    private static ImGuiMouseButton ImGuiButton(MouseButton button) => button switch
    {
        MouseButton.Right => ImGuiMouseButton.Right,
        MouseButton.Middle => ImGuiMouseButton.Middle,
        _ => ImGuiMouseButton.Left,
    };

    /// <summary>The keys the Scene view uses.</summary>
    private static ImGuiKey? ImGuiKeyOf(Key key) => key switch
    {
        Key.A => ImGuiKey.A,
        Key.C => ImGuiKey.C,
        Key.D => ImGuiKey.D,
        Key.S => ImGuiKey.S,
        Key.V => ImGuiKey.V,
        Key.Escape => ImGuiKey.Escape,
        Key.Enter => ImGuiKey.Enter,
        Key.Q => ImGuiKey.Q,
        Key.W => ImGuiKey.W,
        Key.E => ImGuiKey.E,
        Key.R => ImGuiKey.R,
        Key.B => ImGuiKey.B,
        Key.I => ImGuiKey.I,
        Key.F => ImGuiKey.F,
        Key.T => ImGuiKey.T,
        Key.F2 => ImGuiKey.F2,
        Key.Delete => ImGuiKey.Delete,
        Key.Left => ImGuiKey.LeftArrow,
        Key.Right => ImGuiKey.RightArrow,
        Key.Up => ImGuiKey.UpArrow,
        Key.Down => ImGuiKey.DownArrow,
        _ => null,
    };
}
