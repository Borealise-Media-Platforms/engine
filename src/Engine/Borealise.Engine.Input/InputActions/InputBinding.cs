// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.InputActions;

/// <summary>
/// One control of one source driving an action: <c>new("move", "keyboard", "W", Component: 1)</c>. <paramref name="Scale"/>
/// turns a key into a direction (-1 for S) or sets a sensitivity; <paramref name="Component"/> is 0 (x) or 1 (y) of a
/// two-dimensional action.
/// </summary>
public sealed record InputBinding(string Action, string Processor, string Control, float Scale = 1f, int Component = 0)
{
    /// <summary>How far a stick or trigger may be off its rest before it counts, 0 to 1; null for the engine's own.</summary>
    public float? DeadZone { get; init; }

    /// <summary>The direction this control stands for in an action of <paramref name="kind"/>, for a rebinding screen's "move left".</summary>
    public InputPart PartOf(InputActionKind kind) => kind == InputActionKind.Button || InputControls.IsAnalog(Control) ? InputPart.Whole
        : (Component, Scale < 0f) switch
        {
            (1, false) => InputPart.Up,
            (1, true) => InputPart.Down,
            (_, true) => InputPart.Left,
            _ => InputPart.Right,
        };
}

/// <summary>What a binding is of its action. An axis is left (less) and right (more).</summary>
public enum InputPart
{
    /// <summary>All of it: a button, a stick, a trigger.</summary>
    Whole,
    Up,
    Left,
    Down,
    Right,
}
