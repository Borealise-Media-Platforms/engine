// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// The quick path of the interpreter: the commonest instructions on the commonest values (int, float, references). It
/// gives exactly what <see cref="Execute"/> would, or declines and leaves everything as it was.
/// </summary>
internal sealed partial class CilExecution
{
    /// <summary>Runs <paramref name="op"/>; false when it is one for the full switch.</summary>
    private bool Quick(in CilInstruction op, CilValue[] args, CilValue[] locals, CilValue[] stack, ref int sp, ref int pc, CilSlot? constrained)
    {
        switch (op.Hot)
        {
            case CilHot.Ldarg:
                stack[sp++] = args[op.Number];
                return true;
            case CilHot.Ldloc:
                stack[sp++] = locals[op.Number];
                return true;
            case CilHot.Int32:
                stack[sp++] = CilValue.I4((int)op.Number);
                return true;
            case CilHot.Stloc:
                if (!Fits(((CilSlot)op.Operand!).Kind, stack[sp - 1].Kind))
                {
                    return false;
                }

                locals[op.Number] = stack[--sp];
                return true;
            case CilHot.Ldfld:
                var read = (CilField)op.Operand!;
                if (stack[sp - 1] is not { Kind: CilKind.Reference, Reference: CilObject from } || from.Type != read.DeclaringType)
                {
                    return false;
                }

                stack[sp - 1] = from.Fields[read.Index];
                return true;
            case CilHot.Stfld:
                var written = (CilField)op.Operand!;
                if (stack[sp - 2] is not { Kind: CilKind.Reference, Reference: CilObject into } || into.Type != written.DeclaringType || !Fits(written.Slot.Kind, stack[sp - 1].Kind))
                {
                    return false;
                }

                sp -= 2;
                into.Fields[written.Index] = stack[sp + 1];
                return true;
            case CilHot.Ldelem:
                if (stack[sp - 2].Reference is not CilArray array || stack[sp - 1].Kind != CilKind.Int32 || (uint)stack[sp - 1].AsInt32 >= (uint)array.Items.Length)
                {
                    return false;
                }

                sp--;
                stack[sp - 1] = array.Items[stack[sp].AsInt32];
                return true;
            case CilHot.Br:
                pc = (int)op.Number;
                return true;
            case CilHot.Brfalse or CilHot.Brtrue:
                if (stack[sp - 1].Kind != CilKind.Int32)
                {
                    return false;
                }

                pc = stack[--sp].AsInt32 != 0 == (op.Hot == CilHot.Brtrue) ? (int)op.Number : pc;
                return true;
            case CilHot.Call:
                sp = Invoke(in op, stack, sp, constrained);
                return true;
            default:
                return Two(in op, stack, ref sp, ref pc);
        }
    }

    /// <summary>Sums and comparisons of two ints or two floats.</summary>
    private static bool Two(in CilInstruction op, CilValue[] stack, ref int sp, ref int pc)
    {
        ref var left = ref stack[sp - 2];
        ref var right = ref stack[sp - 1];
        if (left.Kind == CilKind.Int32 && right.Kind == CilKind.Int32)
        {
            var (a, b) = (left.AsInt32, right.AsInt32);
            switch (op.Hot)
            {
                case CilHot.Add: left = CilValue.I4(unchecked(a + b)); break;
                case CilHot.Sub: left = CilValue.I4(unchecked(a - b)); break;
                case CilHot.Mul: left = CilValue.I4(unchecked(a * b)); break;
                default:
                    pc = a < b == (op.Hot == CilHot.Blt) ? (int)op.Number : pc;
                    sp -= 2;
                    return true;
            }

            sp--;
            return true;
        }

        if (left.Kind != CilKind.Float32 || right.Kind != CilKind.Float32 || op.Hot is CilHot.Blt or CilHot.Bge) // comparisons with NaN are the full switch's
        {
            return false;
        }

        var (x, y) = ((float)left.AsDouble, (float)right.AsDouble);
        left = CilValue.R4(op.Hot switch { CilHot.Add => x + y, CilHot.Sub => x - y, _ => x * y });
        sp--;
        return true;
    }

    /// <summary>A value of this kind is stored in this slot as it is.</summary>
    private static bool Fits(CilSlotKind slot, CilKind value) =>
        value switch
        {
            CilKind.Int32 => slot is CilSlotKind.I4 or CilSlotKind.U4,
            CilKind.Float32 => slot == CilSlotKind.R4,
            CilKind.Reference => slot == CilSlotKind.Object,
            _ => false,
        };
}
