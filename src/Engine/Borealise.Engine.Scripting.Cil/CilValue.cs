// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>The kinds of value on the evaluation stack (ECMA-335 III.1.1). Native integers are 64-bit on every platform.</summary>
public enum CilKind : byte
{
    None,
    Int32,
    Int64,
    /// <summary>A float64 (the F of ECMA-335).</summary>
    Float,
    /// <summary>A float32: kept apart from <see cref="Float"/> because the runtime computes with it in single precision.</summary>
    Float32,
    Reference,
    Address,
}

/// <summary>
/// One value of the guest: a 32- or 64-bit integer, a float (kept as a double, as on the CIL stack), a reference
/// (null, a <see cref="string"/>, a <see cref="CilObject"/>, a <see cref="CilArray"/> or a boxed primitive) or a
/// managed address (<see cref="CilAddress"/>).
/// </summary>
public readonly struct CilValue : IEquatable<CilValue>
{
    private readonly long _bits;

    private CilValue(CilKind kind, long bits, object? reference)
    {
        Kind = kind;
        _bits = bits;
        Reference = reference;
    }

    public CilKind Kind { get; }

    /// <summary>The referenced object of a <see cref="CilKind.Reference"/>, or the <see cref="CilAddress"/> of an address.</summary>
    public object? Reference { get; }

    public int AsInt32 => (int)_bits;

    public long AsInt64 => _bits;

    public double AsDouble => BitConverter.Int64BitsToDouble(_bits);

    public CilAddress AsAddress => (CilAddress)Reference!;

    public static CilValue Null { get; } = new(CilKind.Reference, 0, null);

    public static CilValue I4(int value) => new(CilKind.Int32, value, null);

    public static CilValue I8(long value) => new(CilKind.Int64, value, null);

    public static CilValue R8(double value) => new(CilKind.Float, BitConverter.DoubleToInt64Bits(value), null);

    public static CilValue R4(float value) => new(CilKind.Float32, BitConverter.DoubleToInt64Bits(value), null);

    public static CilValue Ref(object? value) => new(CilKind.Reference, 0, value);

    public static CilValue Addr(CilAddress address) => new(CilKind.Address, 0, address);

    public static CilValue Bool(bool value) => I4(value ? 1 : 0);

    public bool Equals(CilValue other) => Kind == other.Kind && _bits == other._bits && Equals(Reference, other.Reference);

    public override bool Equals(object? obj) => obj is CilValue other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Kind, _bits, Reference);

    public static bool operator ==(CilValue left, CilValue right) => left.Equals(right);

    public static bool operator !=(CilValue left, CilValue right) => !left.Equals(right);

    public override string ToString() => Kind switch
    {
        CilKind.Int32 => $"int32 {AsInt32}",
        CilKind.Int64 => $"int64 {AsInt64}",
        CilKind.Float => $"float64 {AsDouble}",
        CilKind.Float32 => $"float32 {(float)AsDouble}",
        CilKind.Address => "address",
        _ => Reference is null ? "null" : $"ref {Reference}",
    };
}
