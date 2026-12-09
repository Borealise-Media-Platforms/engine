// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.InputActions;

/// <summary>How an action's fed values are shaped.</summary>
public enum InputActionKind
{
    /// <summary>Held at 0.5 or more; the value is clamped to [-1, 1].</summary>
    Button,

    /// <summary>One value in [-1, 1] (opposite keys cancel out).</summary>
    Axis,

    /// <summary>Two values, each in [-1, 1], at most length 1 (movement: diagonals are not faster).</summary>
    Vector,

    /// <summary>Two values as fed, unclamped (mouse look: pixels this frame times the sensitivity).</summary>
    Delta,
}

/// <summary>
/// What the game asks for (move, interact, open the menu) instead of a key. Its state is this frame's, the same for
/// every reader: <see cref="WasPressed"/> is true for one frame. An action its contexts hide reads as released, and a
/// control still held when it comes back does not count as a new press.
/// </summary>
public sealed class InputAction
{
    private bool _rawHeld;

    internal InputAction(string id, InputActionKind kind) => (Id, Kind) = (id, kind);

    public string Id { get; }

    public InputActionKind Kind { get; }

    public Vector2 Vector { get; private set; }

    public float Value => Vector.X;

    public bool IsHeld { get; private set; }

    public bool WasPressed { get; private set; }

    public bool WasReleased { get; private set; }

    /// <summary>The active contexts let it through this frame.</summary>
    public bool Available { get; private set; } = true;

    internal Vector2 Fed { get; set; }

    internal void Publish(bool available)
    {
        var value = Shape(Fed);
        var held = Kind == InputActionKind.Button ? MathF.Abs(value.X) >= 0.5f : value != Vector2.Zero;
        var wasHeld = IsHeld;
        Available = available;
        IsHeld = available && held;
        WasPressed = IsHeld && !_rawHeld;
        WasReleased = wasHeld && !IsHeld;
        Vector = available ? value : Vector2.Zero;
        _rawHeld = held;
        Fed = Vector2.Zero;
    }

    internal void Reset()
    {
        (Fed, Vector, IsHeld, WasPressed, WasReleased) = (Vector2.Zero, Vector2.Zero, false, false, false);
        _rawHeld = true; // whatever is held now must be let go before it presses again
    }

    private Vector2 Shape(Vector2 fed) => Kind switch
    {
        InputActionKind.Button or InputActionKind.Axis => new Vector2(Math.Clamp(fed.X, -1f, 1f), 0f),
        InputActionKind.Vector => Vector2.ClampMagnitude(new Vector2(Math.Clamp(fed.X, -1f, 1f), Math.Clamp(fed.Y, -1f, 1f)), 1f),
        _ => fed,
    };
}
