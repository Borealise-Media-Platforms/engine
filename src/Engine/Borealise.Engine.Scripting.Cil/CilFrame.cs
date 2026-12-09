// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Reflection.Metadata;

namespace Borealise.Engine.Scripting.Cil;

internal enum CilFrameMode
{
    Body,
    Finally,
    Filter,
}

/// <summary>A protected block and its handler, as instruction indexes (ends exclusive).</summary>
internal sealed record CilRegion(ExceptionRegionKind Kind, int TryStart, int TryEnd, int HandlerStart, int HandlerEnd, int FilterStart, CilSlot? CatchType)
{
    public bool Protects(int pc) => pc >= TryStart && pc < TryEnd;

    public bool Handles(int pc) => pc >= HandlerStart && pc < HandlerEnd;
}

/// <summary>A running guest method: its arguments, locals and evaluation stack, and which instruction runs.</summary>
internal sealed class CilFrame(CilMethod method, CilValue[] args, CilValue[] locals, CilValue[] stack)
{
    public CilMethod Method { get; } = method;

    public CilValue[] Args { get; } = args;

    public CilValue[] Locals { get; } = locals;

    public CilValue[] Stack { get; } = stack;

    /// <summary>The instruction running now: where an exception is raised from.</summary>
    public int Current { get; set; }

    /// <summary>The exception each catch handler (by region) is handling, for <c>rethrow</c>.</summary>
    public CilObject?[] Caught { get; } = new CilObject?[method.Regions.Length];
}

/// <summary>A guest exception on its way up through guest frames (and the host functions between them).</summary>
internal sealed class CilGuestException(CilObject value) : Exception($"{value.Type.FullName}: {CilBuiltins.MessageOf(value)}")
{
    public CilObject Value { get; } = value;
}
