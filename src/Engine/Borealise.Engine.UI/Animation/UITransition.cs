// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI;

/// <summary>
/// How an element comes and goes (<see cref="UITransitions.Present{T}"/>): it enters from <see cref="Offset"/> and
/// <see cref="Scale"/> at opacity 0 and leaves the same way. The presets keep timing the same across a game; under
/// <see cref="Design.ReducedMotion"/> only the fade plays, shortened.
/// </summary>
public sealed record UITransition(Vector2 Offset, float Scale, float EnterSeconds, float ExitSeconds, Easing EnterEasing = Easing.CubicOut)
{
    private const float ReducedSeconds = 0.08f;

    public static UITransition Fade { get; } = new(Vector2.Zero, 1f, 0.16f, 0.12f);

    public static UITransition FadeScale { get; } = new(Vector2.Zero, 0.96f, 0.2f, 0.14f);

    public static UITransition SlideFromLeft { get; } = new(new Vector2(-24f, 0f), 1f, 0.24f, 0.16f);

    public static UITransition SlideFromRight { get; } = new(new Vector2(24f, 0f), 1f, 0.24f, 0.16f);

    public static UITransition SlideFromBottom { get; } = new(new Vector2(0f, 14f), 1f, 0.28f, 0.16f, Easing.BackOut);

    /// <summary>Dialogs and other modals: a small pop in, a quick fade out.</summary>
    public static UITransition Modal { get; } = new(Vector2.Zero, 0.94f, 0.22f, 0.12f, Easing.BackOut);

    /// <summary>A panel opening downwards (a dropdown, an expanded section).</summary>
    public static UITransition PanelExpand { get; } = new(new Vector2(0f, -8f), 0.98f, 0.18f, 0.12f);

    internal Motion Enter => Motion.Tween(Design.ReducedMotion ? MathF.Min(EnterSeconds, ReducedSeconds) : EnterSeconds, EnterEasing);

    internal Motion Exit => Motion.Tween(Design.ReducedMotion ? MathF.Min(ExitSeconds, ReducedSeconds) : ExitSeconds, Easing.QuadOut);
}
