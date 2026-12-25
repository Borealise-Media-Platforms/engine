// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine;

/// <summary>Who makes Borealise.Engine, as its editor, the <c>brls</c> tool and the start of every game made with it show it.</summary>
public static class EngineCredits
{
    public const string Name = "Borealise.Engine";

    /// <summary>Who develops the engine.</summary>
    public const string Developer = "nikt_ani_nic";

    /// <summary>Who made the original it grew from.</summary>
    public const string OriginalAuthors = "norelock and mrmatek11";

    public const string MadeWith = $"Made with {Name}";

    public const string Line = $"Developed by {Developer}";

    /// <summary>For a smaller line under <see cref="Line"/>.</summary>
    public const string Origin = $"Original by {OriginalAuthors}";

    /// <summary>Where players find the engine, as every game's start shows it.</summary>
    public const string Address = "borealise.app/engine";

    /// <summary><see cref="Address"/> as a link. It says "from a game" and nothing about which one or who plays it.</summary>
    public const string Link = $"https://{Address}/?ref=game";
}
