// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.InputActions;

/// <summary>
/// One frame being collected: processors feed bound controls here, sources add up per action (opposite directions
/// cancel, keyboard and mouse together are summed and then shaped by the action's kind).
/// </summary>
public sealed class InputFrame
{
    private const float Noise = 0.01f;
    private readonly Dictionary<string, InputAction> _actions;
    private readonly Dictionary<string, List<InputBinding>> _bindings;

    internal InputFrame(Dictionary<string, InputAction> actions, Dictionary<string, List<InputBinding>> bindings) =>
        (_actions, _bindings) = (actions, bindings);

    /// <summary>The player whose actions are collected; null for the game's own, which any device drives.</summary>
    public InputPlayer? Player { get; internal init; }

    /// <summary>The bindings that name this processor.</summary>
    public IReadOnlyList<InputBinding> BindingsOf(InputProcessor processor)
    {
        ArgumentNullException.ThrowIfNull(processor);
        return _bindings.TryGetValue(processor.Id, out var list) ? list : [];
    }

    /// <summary>Adds a control's raw value (times the binding's scale) to its action; a value past noise counts as input.</summary>
    public void Feed(InputProcessor processor, InputBinding binding, float value)
    {
        ArgumentNullException.ThrowIfNull(processor);
        ArgumentNullException.ThrowIfNull(binding);
        if (MathF.Abs(value) <= Noise || !_actions.TryGetValue(binding.Action, out var action))
        {
            return;
        }

        processor.ReceivedInput = true;
        var scaled = value * binding.Scale;
        action.Fed += binding.Component == 1 ? new Vector2(0f, scaled) : new Vector2(scaled, 0f);
    }
}
