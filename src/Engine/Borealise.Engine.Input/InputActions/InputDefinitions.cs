// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine.InputActions;

/// <summary>What one entry of an action's controls is.</summary>
public enum InputBindingShape
{
    /// <summary>One control.</summary>
    One,

    /// <summary>Two controls that push an axis each way: less, more.</summary>
    Pair,

    /// <summary>Four controls as directions: up, left, down, right.</summary>
    Directions,

    /// <summary>Two controls that are the x and y of a stick or a movement.</summary>
    Stick,
}

/// <summary>One entry of an action's controls as a project keeps it: a control ("keyboard/Space"), or a few that belong together.</summary>
public sealed class InputBindingSet
{
    public InputBindingSet(InputBindingShape shape, params string[] controls)
    {
        ArgumentNullException.ThrowIfNull(controls);
        (Shape, Controls) = (shape, [.. Enumerable.Range(0, CountOf(shape)).Select(i => i < controls.Length ? controls[i] : "")]);
    }

    public InputBindingShape Shape { get; }

    /// <summary>"device/control" each, in the shape's order; empty where nothing is chosen yet.</summary>
    public string[] Controls { get; }

    /// <summary>Sensitivity; negative turns it around.</summary>
    public float Scale { get; set; } = 1f;

    /// <inheritdoc cref="InputBinding.DeadZone"/>
    public float? DeadZone { get; set; }

    /// <summary>A single control drives the y of a two-dimensional action.</summary>
    public bool Vertical { get; set; }

    public static int CountOf(InputBindingShape shape) => shape switch { InputBindingShape.One => 1, InputBindingShape.Directions => 4, _ => 2 };

    public static (string Device, string Control) Split(string control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.IndexOf('/', StringComparison.Ordinal) is var at and > 0 ? (control[..at], control[(at + 1)..]) : ("", control);
    }

    /// <summary>The shapes that make sense for an action.</summary>
    public static IReadOnlyList<InputBindingShape> ShapesFor(InputActionKind kind) => kind switch
    {
        InputActionKind.Button => [InputBindingShape.One],
        InputActionKind.Axis => [InputBindingShape.One, InputBindingShape.Pair],
        _ => [InputBindingShape.Directions, InputBindingShape.Stick, InputBindingShape.One],
    };

    /// <summary>The bindings the running game reads.</summary>
    public IEnumerable<InputBinding> For(string action)
    {
        for (var i = 0; i < Controls.Length; i++)
        {
            if (Controls[i].Length == 0)
            {
                continue;
            }

            var (device, control) = Split(Controls[i]);
            var (sign, component) = Shape switch
            {
                InputBindingShape.Pair => (i == 0 ? -1f : 1f, 0),
                InputBindingShape.Directions => (i is 1 or 2 ? -1f : 1f, i is 0 or 2 ? 1 : 0), // up, left, down, right
                InputBindingShape.Stick => (1f, i),
                _ => (1f, Vertical ? 1 : 0),
            };
            yield return new InputBinding(action, device, control, sign * Scale, component) { DeadZone = DeadZone };
        }
    }
}

/// <summary>An action as a project defines it.</summary>
public sealed class InputActionDefinition
{
    public required string Name { get; set; }

    public InputActionKind Kind { get; set; }

    public List<InputBindingSet> Bindings { get; init; } = [];

    public IEnumerable<InputBinding> Defaults => Bindings.SelectMany(b => b.For(Name));
}
