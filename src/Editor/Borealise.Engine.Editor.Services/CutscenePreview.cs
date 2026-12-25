// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// Shows a moment of a <see cref="Cutscene"/> in the edit scene: things stand where they would then. They are only lent for that:
/// <see cref="PutBack"/> runs before the scene is saved, compared, played or replaced, so that a look never becomes a change.
/// </summary>
public sealed class CutscenePreview
{
    private Cutscene? _shown;

    /// <summary>The cutscene that is being looked at.</summary>
    public Cutscene? Shown => _shown is { IsDestroyed: false } shown ? shown : null;

    /// <summary>The moment that is shown, in seconds.</summary>
    public float Time { get; private set; }

    /// <summary>What is said at that moment.</summary>
    public string Caption => Shown?.Caption ?? "";

    public void Look(Cutscene cutscene, float time)
    {
        ArgumentNullException.ThrowIfNull(cutscene);
        if (_shown != cutscene)
        {
            PutBack();
            cutscene.Begin();
            _shown = cutscene;
        }

        Time = Math.Clamp(time, 0f, cutscene.Length);
        cutscene.Look(Time);
    }

    /// <summary>Everything as it was. Safe to call at any time.</summary>
    public void PutBack()
    {
        Shown?.PutBack();
        (_shown, Time) = (null, 0f);
    }
}
