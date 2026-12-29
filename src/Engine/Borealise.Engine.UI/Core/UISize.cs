// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.UI;

/// <summary>How large the player wants the interface: <see cref="UIDocument.InterfaceSize"/>, kept with <see cref="Save"/> like the chosen theme.</summary>
internal static class UISize
{
    private const string Saved = "ui.size";

    public static float Chosen
    {
        get => Fit(Save.Get(Saved, 100f));
        set
        {
            if (Fit(value) is var size && size != Chosen)
            {
                Save.Set(Saved, size);
            }
        }
    }

    private static float Fit(float size) => float.IsFinite(size) ? Math.Clamp(size, 80f, 150f) : 100f;
}
