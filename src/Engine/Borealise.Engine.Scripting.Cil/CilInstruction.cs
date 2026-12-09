// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

using System.Reflection.Metadata;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// One decoded instruction. Short and numbered forms are folded into one opcode (<c>ldloc.1</c> is <c>ldloc 1</c>,
/// <c>br.s</c> is <c>br</c>), branch targets are instruction indexes and tokens are resolved to what they name.
/// </summary>
internal readonly struct CilInstruction(ILOpCode code, long number, object? operand)
{
    public ILOpCode Code { get; } = code;

    /// <summary>A constant (a float's bits), a local or argument index, or a branch target.</summary>
    public long Number { get; } = number;

    /// <summary>A <see cref="CilMethod"/>, <see cref="CilHostCall"/>, <see cref="CilField"/>, <see cref="CilBinding"/>,
    /// <see cref="CilSlot"/>, string or switch targets (<see cref="int"/>[]).</summary>
    public object? Operand { get; } = operand;

    public override string ToString() => $"{Code} {Number} {Operand}";
}

/// <summary>A call to a host method: its binding, how many values it takes (with <c>this</c>), whether it returns one.</summary>
internal sealed record CilHostCall(CilBinding Binding, string Key, int ArgumentCount, bool HasThis, bool Returns, string DeclaringType)
{
    /// <summary>The instantiated host generic type the method is called on (its type arguments with it); null otherwise.</summary>
    public CilSlot? Type { get; init; }

    /// <summary>The type arguments of a generic host method.</summary>
    public CilSlot[] MethodArguments { get; init; } = [];

    /// <summary>For a delegate type's constructor: how many parameters its delegates take.</summary>
    public int DelegateArity { get; init; }

    /// <summary>Pushed by <c>ldvirtftn</c>: a delegate over it lets guest overrides run (<c>ToString</c>).</summary>
    public bool Virtual { get; init; }
}
