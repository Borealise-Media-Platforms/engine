// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Animator;

/// <summary>A clip a state can play.</summary>
/// <param name="Value">What the file says: a model clip's name, or <c>asset:&lt;guid&gt;</c>.</param>
internal readonly record struct AnimatorClip(string Label, string Value);

/// <summary>What the Animator has selected: a state, "Any State" or a transition (one at a time).</summary>
internal sealed class AnimatorSelection
{
    public AnimatorGraphState? State { get; private set; }

    public bool Any { get; private set; }

    public AnimatorGraphTransition? Transition { get; private set; }

    public event Action? Changed;

    public void Select(AnimatorGraphState? state, bool any, AnimatorGraphTransition? transition)
    {
        if (ReferenceEquals(state, State) && any == Any && ReferenceEquals(transition, Transition))
        {
            return;
        }

        (State, Any, Transition) = (state, any, transition);
        Changed?.Invoke();
    }
}
