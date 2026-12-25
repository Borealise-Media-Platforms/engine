// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine;

/// <summary>Who makes Borealise.Engine, as its editor, the <c>brls</c> tool and the start of every game made with it show it.</summary>
public static class EngineCredits
{
    public const string Name = "Borealise.Engine";

    /// <summary>Who made the engine.</summary>
    public const string Creator = "norelock";

    /// <summary>Who carries it on.</summary>
    public const string Maintainer = "nikt_ani_nic";

    /// <summary>Everybody else whose work is in it, by their commits; add yourself with your first.</summary>
    public static readonly IReadOnlyList<string> Contributors = ["mrmatek11"];

    public const string MadeWith = $"Made with {Name}";

    public const string Line = $"Created by {Creator}, continued by {Maintainer}";

    /// <summary>Where players find the engine, as every game's start shows it.</summary>
    public const string Address = "borealise.app/engine";

    /// <summary><see cref="Address"/> as a link. It says "from a game" and nothing about which one or who plays it.</summary>
    public const string Link = $"https://{Address}/?ref=game";

    /// <summary>"With mrmatek11": the others, for a line under <see cref="Line"/>.</summary>
    public static string With => $"With {string.Join(", ", Contributors)}";
}
