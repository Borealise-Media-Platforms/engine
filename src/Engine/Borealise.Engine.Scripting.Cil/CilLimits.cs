// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// How much one call into the guest may do before it is stopped with a <see cref="CilFaultKind.Budget"/> fault. The
/// budgets restart with each call from the host (an event, a frame's update), so a script cannot hang the game.
/// </summary>
public sealed record CilLimits
{
    /// <summary>The highest <see cref="MaxStringLength"/> a host can set.</summary>
    public const int MaxStringLengthCap = 1 << 24;

    /// <summary>IL instructions per call.</summary>
    public long MaxInstructions { get; init; } = 1_000_000;

    /// <summary>Guest calls nested in one another (deep recursion).</summary>
    public int MaxCallDepth { get; init; } = 128;

    /// <summary>Values allocated per call: one per object, plus its fields, array elements and string characters.</summary>
    public long MaxAllocations { get; init; } = 4_000_000;

    public int MaxArrayLength { get; init; } = 1_000_000;

    public int MaxStringLength { get; init; } = 1_000_000;

    /// <summary>Async methods waiting and timers running at once, kept between calls (unlike the budgets above).</summary>
    public int MaxPendingTasks { get; init; } = 10_000;
}
