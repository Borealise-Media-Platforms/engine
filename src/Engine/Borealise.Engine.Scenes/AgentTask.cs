// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine;

/// <summary>What an <c>Agent2D</c> or <c>Agent3D</c> does by itself.</summary>
public enum AgentTask
{
    /// <summary>Nothing, until code says <c>GoTo</c>.</summary>
    Wait,

    /// <summary>Goes after the target while it is within sight distance.</summary>
    Chase,

    /// <summary>Runs from the target.</summary>
    Flee,

    /// <summary>From one of its points to the next, round and round.</summary>
    Patrol,

    /// <summary>Strolls around where it started.</summary>
    Wander,

    /// <summary>Patrols, goes after the target when it notices it, and back to its points when it has lost it.</summary>
    Guard,
}
