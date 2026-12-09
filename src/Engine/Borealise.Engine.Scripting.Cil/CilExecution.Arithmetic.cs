// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

using System.Reflection.Metadata;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// Arithmetic, comparisons and conversions, written as the same C# operators on the same types, so the runtime gives
/// the guest exactly what compiled IL gets (overflow, division by zero, saturating float conversions).
/// </summary>
internal sealed partial class CilExecution
{
    private static bool IsTrue(CilValue value) => value.Kind switch
    {
        CilKind.Int32 => value.AsInt32 != 0,
        CilKind.Int64 => value.AsInt64 != 0,
        CilKind.Reference => value.Reference is not null,
        CilKind.Address => true,
        _ => throw CilFault.InvalidProgram($"tests a {value.Kind} as a condition"),
    };

    private static bool Compare(ILOpCode op, CilValue a, CilValue b)
    {
        if (a.Kind is CilKind.Float or CilKind.Float32 || b.Kind is CilKind.Float or CilKind.Float32)
        {
            double x = CilSlot.Float(a), y = CilSlot.Float(b);
            return op switch
            {
                ILOpCode.Beq or ILOpCode.Ceq => x == y,
                ILOpCode.Bne_un => !(x == y),
                ILOpCode.Bge => x >= y,
                ILOpCode.Bgt or ILOpCode.Cgt => x > y,
                ILOpCode.Ble => x <= y,
                ILOpCode.Blt or ILOpCode.Clt => x < y,
                ILOpCode.Bge_un => !(x < y),
                ILOpCode.Bgt_un or ILOpCode.Cgt_un => !(x <= y),
                ILOpCode.Ble_un => !(x > y),
                _ => !(x >= y), // blt.un, clt.un
            };
        }

        if (a.Kind is CilKind.Reference or CilKind.Address || b.Kind is CilKind.Reference or CilKind.Address)
        {
            var same = a.Kind == b.Kind && (a.Kind == CilKind.Reference
                ? ReferenceEquals(a.Reference, b.Reference)
                : a.AsAddress.SameAs(b.AsAddress));
            return op switch
            {
                ILOpCode.Beq or ILOpCode.Ceq => same,
                ILOpCode.Bne_un or ILOpCode.Cgt_un => !same, // cgt.un with null is C#'s "is not null"
                _ => throw CilFault.InvalidProgram($"orders references with {op}"),
            };
        }

        if (a.Kind == CilKind.Int32 && b.Kind == CilKind.Int32)
        {
            int x = a.AsInt32, y = b.AsInt32;
            return op switch
            {
                ILOpCode.Beq or ILOpCode.Ceq => x == y,
                ILOpCode.Bne_un => x != y,
                ILOpCode.Bge => x >= y,
                ILOpCode.Bgt or ILOpCode.Cgt => x > y,
                ILOpCode.Ble => x <= y,
                ILOpCode.Blt or ILOpCode.Clt => x < y,
                ILOpCode.Bge_un => (uint)x >= (uint)y,
                ILOpCode.Bgt_un or ILOpCode.Cgt_un => (uint)x > (uint)y,
                ILOpCode.Ble_un => (uint)x <= (uint)y,
                _ => (uint)x < (uint)y,
            };
        }

        long p = CilSlot.Integer(a), q = CilSlot.Integer(b);
        return op switch
        {
            ILOpCode.Beq or ILOpCode.Ceq => p == q,
            ILOpCode.Bne_un => p != q,
            ILOpCode.Bge => p >= q,
            ILOpCode.Bgt or ILOpCode.Cgt => p > q,
            ILOpCode.Ble => p <= q,
            ILOpCode.Blt or ILOpCode.Clt => p < q,
            ILOpCode.Bge_un => (ulong)p >= (ulong)q,
            ILOpCode.Bgt_un or ILOpCode.Cgt_un => (ulong)p > (ulong)q,
            ILOpCode.Ble_un => (ulong)p <= (ulong)q,
            _ => (ulong)p < (ulong)q,
        };
    }

    private static CilValue Binary(ILOpCode op, CilValue a, CilValue b)
    {
        if (op is ILOpCode.Shl or ILOpCode.Shr or ILOpCode.Shr_un)
        {
            var amount = (int)CilSlot.Integer(b);
            return a.Kind switch
            {
                CilKind.Int32 => CilValue.I4(op switch { ILOpCode.Shl => a.AsInt32 << amount, ILOpCode.Shr => a.AsInt32 >> amount, _ => (int)((uint)a.AsInt32 >> amount) }),
                CilKind.Int64 => CilValue.I8(op switch { ILOpCode.Shl => a.AsInt64 << amount, ILOpCode.Shr => a.AsInt64 >> amount, _ => (long)((ulong)a.AsInt64 >> amount) }),
                _ => throw CilFault.InvalidProgram($"shifts a {a.Kind}"),
            };
        }

        if (a.Kind == CilKind.Float32 && b.Kind == CilKind.Float32)
        {
            float x = (float)a.AsDouble, y = (float)b.AsDouble; // single precision, as the runtime computes float32
            return CilValue.R4(op switch
            {
                ILOpCode.Add => x + y,
                ILOpCode.Sub => x - y,
                ILOpCode.Mul => x * y,
                ILOpCode.Div => x / y,
                ILOpCode.Rem => x % y,
                _ => throw CilFault.InvalidProgram($"uses {op} on floats"),
            });
        }

        if (a.Kind is CilKind.Float or CilKind.Float32 && b.Kind is CilKind.Float or CilKind.Float32)
        {
            double x = a.AsDouble, y = b.AsDouble;
            return CilValue.R8(op switch
            {
                ILOpCode.Add => x + y,
                ILOpCode.Sub => x - y,
                ILOpCode.Mul => x * y,
                ILOpCode.Div => x / y,
                ILOpCode.Rem => x % y,
                _ => throw CilFault.InvalidProgram($"uses {op} on floats"),
            });
        }

        if (a.Kind == CilKind.Int32 && b.Kind == CilKind.Int32)
        {
            int x = a.AsInt32, y = b.AsInt32;
            return CilValue.I4(op switch
            {
                ILOpCode.Add => unchecked(x + y),
                ILOpCode.Sub => unchecked(x - y),
                ILOpCode.Mul => unchecked(x * y),
                ILOpCode.Div => x / y,
                ILOpCode.Div_un => (int)((uint)x / (uint)y),
                ILOpCode.Rem => x % y,
                ILOpCode.Rem_un => (int)((uint)x % (uint)y),
                ILOpCode.And => x & y,
                ILOpCode.Or => x | y,
                ILOpCode.Xor => x ^ y,
                ILOpCode.Add_ovf => checked(x + y),
                ILOpCode.Add_ovf_un => (int)checked((uint)x + (uint)y),
                ILOpCode.Sub_ovf => checked(x - y),
                ILOpCode.Sub_ovf_un => (int)checked((uint)x - (uint)y),
                ILOpCode.Mul_ovf => checked(x * y),
                _ => (int)checked((uint)x * (uint)y), // mul.ovf.un
            });
        }

        long p = CilSlot.Integer(a), q = CilSlot.Integer(b);
        return CilValue.I8(op switch
        {
            ILOpCode.Add => unchecked(p + q),
            ILOpCode.Sub => unchecked(p - q),
            ILOpCode.Mul => unchecked(p * q),
            ILOpCode.Div => p / q,
            ILOpCode.Div_un => (long)((ulong)p / (ulong)q),
            ILOpCode.Rem => p % q,
            ILOpCode.Rem_un => (long)((ulong)p % (ulong)q),
            ILOpCode.And => p & q,
            ILOpCode.Or => p | q,
            ILOpCode.Xor => p ^ q,
            ILOpCode.Add_ovf => checked(p + q),
            ILOpCode.Add_ovf_un => (long)checked((ulong)p + (ulong)q),
            ILOpCode.Sub_ovf => checked(p - q),
            ILOpCode.Sub_ovf_un => (long)checked((ulong)p - (ulong)q),
            ILOpCode.Mul_ovf => checked(p * q),
            _ => (long)checked((ulong)p * (ulong)q),
        });
    }

    private static CilValue Unary(ILOpCode op, CilValue value) => (op, value.Kind) switch
    {
        (ILOpCode.Neg, CilKind.Int32) => CilValue.I4(unchecked(-value.AsInt32)),
        (ILOpCode.Neg, CilKind.Int64) => CilValue.I8(unchecked(-value.AsInt64)),
        (ILOpCode.Neg, CilKind.Float) => CilValue.R8(-value.AsDouble),
        (ILOpCode.Neg, CilKind.Float32) => CilValue.R4(-(float)value.AsDouble),
        (ILOpCode.Not, CilKind.Int32) => CilValue.I4(~value.AsInt32),
        (ILOpCode.Not, CilKind.Int64) => CilValue.I8(~value.AsInt64),
        (ILOpCode.Ckfinite, CilKind.Float or CilKind.Float32) => double.IsFinite(value.AsDouble) ? value : throw new ArithmeticException("Number is not finite."),
        _ => throw CilFault.InvalidProgram($"uses {op} on a {value.Kind}"),
    };

    private static CilValue Convert(ILOpCode op, CilValue value)
    {
        if (value.Kind is CilKind.Float or CilKind.Float32)
        {
            var d = value.AsDouble;
            return op switch
            {
                ILOpCode.Conv_i1 => CilValue.I4((sbyte)d),
                ILOpCode.Conv_i2 => CilValue.I4((short)d),
                ILOpCode.Conv_i4 => CilValue.I4((int)d),
                ILOpCode.Conv_i8 or ILOpCode.Conv_i => CilValue.I8((long)d),
                ILOpCode.Conv_u1 => CilValue.I4((byte)d),
                ILOpCode.Conv_u2 => CilValue.I4((ushort)d),
                ILOpCode.Conv_u4 => CilValue.I4((int)(uint)d),
                ILOpCode.Conv_u8 or ILOpCode.Conv_u => CilValue.I8((long)(ulong)d),
                ILOpCode.Conv_r4 => CilValue.R4((float)d),
                ILOpCode.Conv_r8 or ILOpCode.Conv_r_un => CilValue.R8(d),
                ILOpCode.Conv_ovf_i1 or ILOpCode.Conv_ovf_i1_un => CilValue.I4(checked((sbyte)d)),
                ILOpCode.Conv_ovf_i2 or ILOpCode.Conv_ovf_i2_un => CilValue.I4(checked((short)d)),
                ILOpCode.Conv_ovf_i4 or ILOpCode.Conv_ovf_i4_un => CilValue.I4(checked((int)d)),
                ILOpCode.Conv_ovf_i8 or ILOpCode.Conv_ovf_i8_un or ILOpCode.Conv_ovf_i or ILOpCode.Conv_ovf_i_un => CilValue.I8(checked((long)d)),
                ILOpCode.Conv_ovf_u1 or ILOpCode.Conv_ovf_u1_un => CilValue.I4(checked((byte)d)),
                ILOpCode.Conv_ovf_u2 or ILOpCode.Conv_ovf_u2_un => CilValue.I4(checked((ushort)d)),
                ILOpCode.Conv_ovf_u4 or ILOpCode.Conv_ovf_u4_un => CilValue.I4((int)checked((uint)d)),
                _ => CilValue.I8((long)checked((ulong)d)), // conv.ovf.u8, conv.ovf.u (and their .un)
            };
        }

        var l = CilSlot.Integer(value);
        var u = value.Kind == CilKind.Int32 ? (uint)value.AsInt32 : (ulong)l; // the source read as unsigned, for .un
        return op switch
        {
            ILOpCode.Conv_i1 => CilValue.I4((sbyte)l),
            ILOpCode.Conv_i2 => CilValue.I4((short)l),
            ILOpCode.Conv_i4 => CilValue.I4((int)l),
            ILOpCode.Conv_i8 or ILOpCode.Conv_i => CilValue.I8(l),
            ILOpCode.Conv_u1 => CilValue.I4((byte)l),
            ILOpCode.Conv_u2 => CilValue.I4((ushort)l),
            ILOpCode.Conv_u4 => CilValue.I4((int)(uint)l),
            ILOpCode.Conv_u8 or ILOpCode.Conv_u => CilValue.I8((long)u),
            ILOpCode.Conv_r4 => CilValue.R4(value.Kind == CilKind.Int32 ? (float)value.AsInt32 : (float)l),
            ILOpCode.Conv_r8 => CilValue.R8(l),
            ILOpCode.Conv_r_un => CilValue.R8(u),
            ILOpCode.Conv_ovf_i1 => CilValue.I4(checked((sbyte)l)),
            ILOpCode.Conv_ovf_i2 => CilValue.I4(checked((short)l)),
            ILOpCode.Conv_ovf_i4 => CilValue.I4(checked((int)l)),
            ILOpCode.Conv_ovf_i8 or ILOpCode.Conv_ovf_i => CilValue.I8(l),
            ILOpCode.Conv_ovf_u1 => CilValue.I4(checked((byte)l)),
            ILOpCode.Conv_ovf_u2 => CilValue.I4(checked((ushort)l)),
            ILOpCode.Conv_ovf_u4 => CilValue.I4((int)checked((uint)l)),
            ILOpCode.Conv_ovf_u8 or ILOpCode.Conv_ovf_u => CilValue.I8((long)checked((ulong)l)),
            ILOpCode.Conv_ovf_i1_un => CilValue.I4(checked((sbyte)u)),
            ILOpCode.Conv_ovf_i2_un => CilValue.I4(checked((short)u)),
            ILOpCode.Conv_ovf_i4_un => CilValue.I4(checked((int)u)),
            ILOpCode.Conv_ovf_i8_un or ILOpCode.Conv_ovf_i_un => CilValue.I8(checked((long)u)),
            ILOpCode.Conv_ovf_u1_un => CilValue.I4(checked((byte)u)),
            ILOpCode.Conv_ovf_u2_un => CilValue.I4(checked((ushort)u)),
            ILOpCode.Conv_ovf_u4_un => CilValue.I4((int)checked((uint)u)),
            _ => CilValue.I8((long)u), // conv.ovf.u8.un, conv.ovf.u.un
        };
    }
}
