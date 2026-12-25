// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine;

/// <summary>Something that moves its object by itself, as a physics body does, and can leave that to somebody else for a while: the object is moved from another computer.</summary>
public interface IGivesWay
{
    bool GivesWay { get; set; }
}
