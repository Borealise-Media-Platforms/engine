// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Microsoft.Extensions.Logging;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>
/// Drives the <see cref="SpriteAnimator"/> of its GameObject with a state machine (<see cref="AnimatorStates"/>): each state shows a sprite
/// animation (<c>"clip": "asset:&lt;guid&gt;"</c>). A clip that plays once stops at its end in a state that loops, too; a state that does not
/// loop stops every clip there. Sprites do not crossfade: a transition's duration means nothing here.
/// <code>GetComponent&lt;SpriteAnimatorController&gt;()!.SetBool("running", speed > 0.1f);</code>
/// </summary>
[ComponentId("Borealise.Engine.SpriteAnimatorController")]
public sealed partial class SpriteAnimatorController : AnimatorStates
{
    private readonly HashSet<string> _warned = [];

    /// <summary>Raised on every state change, with the state left (null at start) and the one entered.</summary>
    public event Action<SpriteAnimatorController, string?, string>? StateChanged;

    protected override float ClipDuration => Animator?.Duration ?? 0f;

    private SpriteAnimator? Animator => GameObject.GetComponent<SpriteAnimator>();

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
            if (_warned.Add(""))
            {
                LogNoAnimator(GameObject.Scene.Logger, GameObject.Name);
            }

            return;
        }

        animator.Speed = state.Speed;
        if (AssetRef.TryParse(state.Clip, out var clip) && !clip.IsNone)
        {
            animator.Play(clip, restart: true, once: !state.Loop);
        }
        else if (_warned.Add(state.Name))
        {
            LogNoClip(GameObject.Scene.Logger, state.Name, GameObject.Name);
        }

        StateChanged?.Invoke(this, previous, state.Name);
    }

    [LoggerMessage(EventId = 2310, Level = LogLevel.Error, Message = "SpriteAnimatorController on '{Owner}' needs a SpriteAnimator on the same GameObject")]
    private static partial void LogNoAnimator(ILogger logger, string owner);

    [LoggerMessage(EventId = 2311, Level = LogLevel.Warning, Message = "The state '{State}' has no sprite animation, so '{Owner}' keeps the picture it has")]
    private static partial void LogNoClip(ILogger logger, string state, string owner);
}
