// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Microsoft.Extensions.Logging;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>
/// Drives the <see cref="ModelAnimator"/> of its GameObject with a state machine (<see cref="AnimatorStates"/>). A transition crossfades
/// to its target state; entering a state sets the animator's clip, speed and looping.
/// </summary>
[ComponentId("Borealise.Engine.ModelAnimatorController")]
public sealed partial class ModelAnimatorController : AnimatorStates
{
    private bool _warnedNoAnimator;

    /// <summary>Raised on every state change, with the state left (null at start) and the one entered.</summary>
    public event Action<ModelAnimatorController, string?, string>? StateChanged;

    protected override float ClipDuration => Animator?.Duration ?? 0f;

    private ModelAnimator? Animator => GameObject.GetComponent<ModelAnimator>();

    /// <summary>The animator plays what the states say, not its own first clip.</summary>
    public override void Awake()
    {
        if (Animator is { } animator)
        {
            animator.PlayOnStart = false;
        }
    }

    protected override void Show(AnimatorState state, string? previous, float fade)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (Animator is not { } animator)
        {
            if (!_warnedNoAnimator)
            {
                _warnedNoAnimator = true;
                LogNoAnimator(GameObject.Scene.Logger, GameObject.Name);
            }

            return;
        }

        (animator.Speed, animator.Loop) = (state.Speed, state.Loop);
        if (fade > 0f && previous is not null)
        {
            animator.CrossFade(state.Clip, fade);
        }
        else
        {
            animator.Play(state.Clip, restart: true);
        }

        StateChanged?.Invoke(this, previous, state.Name);
    }

    [LoggerMessage(EventId = 1411, Level = LogLevel.Error, Message = "ModelAnimatorController on '{Owner}' needs a ModelAnimator on the same GameObject")]
    private static partial void LogNoAnimator(ILogger logger, string owner);
}
