// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

using System.Reflection.Metadata;

namespace Borealise.Engine.Scripting.Cil;

internal sealed partial class CilLoader
{
    /// <summary>
    /// Follows every path through the method: the stack never underflows or outgrows .maxstack, every branch target
    /// sees one stack depth, <c>ret</c> leaves exactly the return value, and no path runs off the end. The interpreter
    /// then needs no stack checks of its own. Value types are checked as the instructions run.
    /// </summary>
    private void VerifyStack(CilMethod method)
    {
        var code = method.Code;
        var depths = new int[code.Length];
        Array.Fill(depths, -1);
        var pending = new Stack<int>();
        depths[0] = 0;
        pending.Push(0);
        foreach (var region in method.Regions)
        {
            // A handler starts with the exception on the stack (a catch, a filter) or with nothing (finally, fault).
            var entry = region.Kind is ExceptionRegionKind.Catch or ExceptionRegionKind.Filter ? 1 : 0;
            foreach (var start in region.FilterStart >= 0 ? [region.HandlerStart, region.FilterStart] : new[] { region.HandlerStart })
            {
                if (depths[start] is not -1 and var known && known != entry)
                {
                    Problem($"handler {start} is entered with different stack depths.");
                    return;
                }

                if (depths[start] == -1)
                {
                    depths[start] = entry;
                    pending.Push(start);
                }
            }
        }
        while (pending.Count > 0)
        {
            var pc = pending.Pop();
            var instruction = code[pc];
            var (pops, pushes) = Effect(instruction, method);
            var depth = depths[pc];
            if (depth < pops)
            {
                Problem($"instruction {pc} ({instruction.Code}) takes more values than the stack holds.");
                return;
            }

            if (instruction.Code == ILOpCode.Ret && depth != pops)
            {
                Problem($"instruction {pc} returns with values left on the stack.");
                return;
            }

            depth = instruction.Code == ILOpCode.Leave ? 0 : depth + pushes - pops; // leave empties the stack
            if (depth > method.MaxStack)
            {
                Problem($"instruction {pc} grows the stack past its declared size.");
                return;
            }

            foreach (var next in Successors(instruction, pc))
            {
                if (next >= code.Length)
                {
                    Problem("a path runs past the end of the method.");
                    return;
                }

                if (depths[next] == -1)
                {
                    depths[next] = depth;
                    pending.Push(next);
                }
                else if (depths[next] != depth)
                {
                    Problem($"instruction {next} is reached with different stack depths.");
                    return;
                }
            }
        }
    }

    private static IEnumerable<int> Successors(CilInstruction instruction, int pc)
    {
        switch (instruction.Code)
        {
            case ILOpCode.Ret or ILOpCode.Throw or ILOpCode.Rethrow or ILOpCode.Endfinally or ILOpCode.Endfilter:
                yield break;
            case ILOpCode.Br or ILOpCode.Leave:
                yield return (int)instruction.Number;
                yield break;
            case ILOpCode.Switch:
                foreach (var target in (int[])instruction.Operand!)
                {
                    yield return target;
                }

                break;
            case ILOpCode.Brfalse or ILOpCode.Brtrue or (>= ILOpCode.Beq and <= ILOpCode.Blt_un):
                yield return (int)instruction.Number;
                break;
        }

        yield return pc + 1;
    }

    private static (int Pops, int Pushes) Effect(CilInstruction instruction, CilMethod method)
    {
        var code = instruction.Code;
        switch (code)
        {
            case ILOpCode.Nop or ILOpCode.Br or ILOpCode.Constrained or ILOpCode.Leave or ILOpCode.Rethrow or ILOpCode.Endfinally:
                return (0, 0);
            case ILOpCode.Throw or ILOpCode.Endfilter:
                return (1, 0);
            case ILOpCode.Ldftn:
                return (0, 1);
            case ILOpCode.Ldvirtftn:
                return (1, 1);
            case ILOpCode.Ldarg or ILOpCode.Ldarga or ILOpCode.Ldloc or ILOpCode.Ldloca or ILOpCode.Ldnull or ILOpCode.Ldc_i4
                or ILOpCode.Ldc_i8 or ILOpCode.Ldc_r4 or ILOpCode.Ldc_r8 or ILOpCode.Ldstr or ILOpCode.Ldsfld or ILOpCode.Ldsflda or ILOpCode.Ldtoken:
                return (0, 1);
            case ILOpCode.Starg or ILOpCode.Stloc or ILOpCode.Pop or ILOpCode.Brtrue or ILOpCode.Brfalse or ILOpCode.Switch
                or ILOpCode.Stsfld or ILOpCode.Initobj:
                return (1, 0);
            case ILOpCode.Dup:
                return (1, 2);
            case ILOpCode.Ret:
                return (method.Return is null ? 0 : 1, 0);
            case >= ILOpCode.Beq and <= ILOpCode.Blt_un:
                return (2, 0);
            case >= ILOpCode.Ldind_i1 and <= ILOpCode.Ldind_ref:
                return (1, 1);
            case (>= ILOpCode.Stind_ref and <= ILOpCode.Stind_r8) or ILOpCode.Stind_i or ILOpCode.Stfld or ILOpCode.Stobj or ILOpCode.Cpobj:
                return (2, 0);
            case (>= ILOpCode.Add and <= ILOpCode.Shr_un) or (>= ILOpCode.Add_ovf and <= ILOpCode.Sub_ovf_un) or (>= ILOpCode.Ceq and <= ILOpCode.Clt_un):
                return (2, 1);
            case (>= ILOpCode.Ldelem_i1 and <= ILOpCode.Ldelem_ref) or ILOpCode.Ldelem or ILOpCode.Ldelema:
                return (2, 1);
            case (>= ILOpCode.Stelem_i and <= ILOpCode.Stelem_ref) or ILOpCode.Stelem:
                return (3, 0);
            case ILOpCode.Call or ILOpCode.Callvirt or ILOpCode.Newobj:
                var (arguments, returns) = instruction.Operand switch
                {
                    CilMethod m => (m.ArgumentCount, m.Return is not null),
                    CilHostCall h => (h.ArgumentCount, h.Returns),
                    _ => (0, false),
                };
                return code == ILOpCode.Newobj ? (arguments - 1, 1) : (arguments, returns ? 1 : 0);
            default:
                return (1, 1); // neg, not, conversions, ckfinite, ldlen, casts, box, unbox, ldobj, ldfld, ldflda, newarr
        }
    }
}
