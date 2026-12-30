// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

using System.Reflection.Metadata;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// One call from the host into the guest and everything it calls, with its budgets. The loader has checked the
/// stack shape of every method, so the loop indexes its stack freely; value kinds are checked as instructions run.
/// </summary>
internal sealed partial class CilExecution(CilLimits limits, CilScheduler scheduler)
{
    /// <summary>The module's async methods and timers.</summary>
    public CilScheduler Scheduler => scheduler;

    private long _instructions = limits.MaxInstructions;
    private long _allocations = limits.MaxAllocations;
    private int _depth;

    /// <summary>Instructions run so far.</summary>
    public long Ran => limits.MaxInstructions - _instructions;

    /// <summary>Work the host did for the guest, in instructions.</summary>
    public void Work(long instructions)
    {
        _instructions -= instructions;
        if (_instructions < 0)
        {
            throw TooLong();
        }
    }

    private CilRuntimeException TooLong() => CilFault.Budget($"Ran more than {limits.MaxInstructions} instructions in one call (endless loop?).");

    /// <summary>A host step that may run guest code or another such step: it counts as a nested call until <see cref="Leave"/>.</summary>
    public void Enter()
    {
        if (++_depth > limits.MaxCallDepth)
        {
            _depth--;
            throw CilFault.Budget($"Calls nested deeper than {limits.MaxCallDepth} (endless recursion?).");
        }
    }

    public void Leave() => _depth--;

    public CilValue Call(CilMethod method, CilValue[] arguments)
    {
        if (method.Code.Length == 0 && method.Native is null)
        {
            throw CilFault.InvalidProgram($"calls {method}, which has no body");
        }

        Enter();
        try
        {
            if (method.IsStatic || method.IsConstructor)
            {
                Initialize(method.DeclaringType);
            }

            return method.Native is { } native ? native(this, arguments) : Run(method, arguments);
        }
        catch (ArithmeticException exception)
        {
            throw new CilRuntimeException(CilFaultKind.Arithmetic, exception.Message, exception) { Method = method.ToString() };
        }
        catch (CilRuntimeException exception) when (exception.Method is null)
        {
            exception.Method = method.ToString();
            throw;
        }
        finally
        {
            _depth--;
        }
    }

    /// <summary>Runs the type's static constructor before its first use (once, even if it fails).</summary>
    public void Initialize(CilType type)
    {
        if (!type.Initialized)
        {
            type.Initialized = true;
            if (type.StaticConstructor is { } constructor)
            {
                Call(constructor, []);
            }
        }
    }

    public void Charge(long values)
    {
        _allocations -= values;
        if (_allocations < 0)
        {
            throw CilFault.Budget($"Allocated more than {limits.MaxAllocations} values in one call.");
        }
    }

    public int MaxStringLength => limits.MaxStringLength;

    /// <summary>A collection may not hold more values than the longest array allowed.</summary>
    public void CheckLength(long length)
    {
        if (length > limits.MaxArrayLength)
        {
            throw CilFault.Budget($"A collection longer than {limits.MaxArrayLength} values.");
        }
    }

    public string ChargeString(string value)
    {
        if (value.Length > limits.MaxStringLength)
        {
            throw CilFault.Budget($"A string longer than {limits.MaxStringLength} characters.");
        }

        Charge(value.Length);
        return value;
    }

    private CilValue Run(CilMethod method, CilValue[] args)
    {
        // The last call's locals and stack are used again: a script's Update runs every frame on every player's machine.
        // Taken, not shared: a method that calls itself makes new ones. After a fault they are simply let go.
        var (locals, stack) = (method.SpareLocals ?? new CilValue[method.Locals.Length], method.SpareStack ?? new CilValue[method.MaxStack + 1]);
        (method.SpareLocals, method.SpareStack) = (null, null);
        for (var i = 0; i < locals.Length; i++)
        {
            locals[i] = method.Locals[i].Default();
        }

        var frame = new CilFrame(method, args, locals, stack);
        var result = method.Regions.Length == 0 ? Execute(frame, 0, null, CilFrameMode.Body) : RunProtected(frame);
        if (method.ReusesFrame)
        {
            System.Array.Clear(locals); // or they would keep what the call held
            System.Array.Clear(stack);
            (method.SpareLocals, method.SpareStack) = (locals, stack);
        }

        return result;
    }

    /// <summary>
    /// Runs the frame's IL from <paramref name="pc"/>: the body until it returns, or a finally (filter) block until its
    /// endfinally (endfilter). A handler starts with the exception it caught on the stack.
    /// </summary>
    private CilValue Execute(CilFrame frame, int pc, CilObject? exception, CilFrameMode mode)
    {
        var (method, code, args, locals, stack) = (frame.Method, frame.Method.Code, frame.Args, frame.Locals, frame.Stack);
        var sp = 0;
        if (exception is not null)
        {
            stack[sp++] = CilValue.Ref(exception);
        }

        CilSlot? constrained = null;
        while (true)
        {
            if (--_instructions < 0)
            {
                throw TooLong();
            }

            frame.Current = pc;
            ref readonly var op = ref code[pc++];
            if (op.Hot != CilHot.None && Quick(in op, args, locals, stack, ref sp, ref pc, constrained))
            {
                constrained = null;
                continue;
            }

            switch (op.Code)
            {
                case ILOpCode.Nop:
                    break;
                case ILOpCode.Ldarg:
                    stack[sp++] = args[op.Number];
                    break;
                case ILOpCode.Ldarga:
                    stack[sp++] = CilValue.Addr(new CilAddress(args, (int)op.Number, (CilSlot)op.Operand!));
                    break;
                case ILOpCode.Starg:
                    args[op.Number] = ((CilSlot)op.Operand!).Store(stack[--sp]);
                    break;
                case ILOpCode.Ldloc:
                    stack[sp++] = locals[op.Number];
                    break;
                case ILOpCode.Ldloca:
                    stack[sp++] = CilValue.Addr(new CilAddress(locals, (int)op.Number, (CilSlot)op.Operand!));
                    break;
                case ILOpCode.Stloc:
                    locals[op.Number] = ((CilSlot)op.Operand!).Store(stack[--sp]);
                    break;
                case ILOpCode.Ldnull:
                    stack[sp++] = CilValue.Null;
                    break;
                case ILOpCode.Ldc_i4:
                    stack[sp++] = CilValue.I4((int)op.Number);
                    break;
                case ILOpCode.Ldc_i8:
                    stack[sp++] = CilValue.I8(op.Number);
                    break;
                case ILOpCode.Ldc_r8:
                    stack[sp++] = CilValue.R8(BitConverter.Int64BitsToDouble(op.Number));
                    break;
                case ILOpCode.Ldc_r4:
                    stack[sp++] = CilValue.R4((float)BitConverter.Int64BitsToDouble(op.Number));
                    break;
                case ILOpCode.Ldstr:
                    stack[sp++] = CilValue.Ref(op.Operand);
                    break;
                case ILOpCode.Dup:
                    stack[sp] = stack[sp - 1];
                    sp++;
                    break;
                case ILOpCode.Pop:
                    sp--;
                    break;
                case ILOpCode.Ret:
                    return method.Return is null ? default : stack[--sp];
                case ILOpCode.Br:
                    pc = (int)op.Number;
                    break;
                case ILOpCode.Brfalse:
                    pc = IsTrue(stack[--sp]) ? pc : (int)op.Number;
                    break;
                case ILOpCode.Brtrue:
                    pc = IsTrue(stack[--sp]) ? (int)op.Number : pc;
                    break;
                case >= ILOpCode.Beq and <= ILOpCode.Blt_un:
                    sp -= 2;
                    pc = Compare(op.Code, stack[sp], stack[sp + 1]) ? (int)op.Number : pc;
                    break;
                case >= ILOpCode.Ceq and <= ILOpCode.Clt_un:
                    sp--;
                    stack[sp - 1] = CilValue.Bool(Compare(op.Code, stack[sp - 1], stack[sp]));
                    break;
                case ILOpCode.Switch:
                    var targets = (int[])op.Operand!;
                    var choice = (uint)CilSlot.Integer(stack[--sp]);
                    pc = choice < targets.Length ? targets[choice] : pc;
                    break;
                case (>= ILOpCode.Add and <= ILOpCode.Shr_un) or (>= ILOpCode.Add_ovf and <= ILOpCode.Sub_ovf_un):
                    sp--;
                    stack[sp - 1] = Binary(op.Code, stack[sp - 1], stack[sp]);
                    break;
                case ILOpCode.Neg or ILOpCode.Not or ILOpCode.Ckfinite:
                    stack[sp - 1] = Unary(op.Code, stack[sp - 1]);
                    break;
                case (>= ILOpCode.Conv_i1 and <= ILOpCode.Conv_u8) or ILOpCode.Conv_r_un or (>= ILOpCode.Conv_ovf_i1_un and <= ILOpCode.Conv_ovf_u_un)
                    or (>= ILOpCode.Conv_ovf_i1 and <= ILOpCode.Conv_ovf_u8) or ILOpCode.Conv_u2 or ILOpCode.Conv_u1 or ILOpCode.Conv_i
                    or ILOpCode.Conv_ovf_i or ILOpCode.Conv_ovf_u or ILOpCode.Conv_u:
                    stack[sp - 1] = Convert(op.Code, stack[sp - 1]);
                    break;
                case (>= ILOpCode.Ldind_i1 and <= ILOpCode.Ldind_ref) or ILOpCode.Ldobj:
                    stack[sp - 1] = Address(stack[sp - 1]).Load();
                    break;
                case (>= ILOpCode.Stind_ref and <= ILOpCode.Stind_r8) or ILOpCode.Stind_i or ILOpCode.Stobj:
                    sp -= 2;
                    Address(stack[sp]).Store(stack[sp + 1]);
                    break;
                case ILOpCode.Cpobj:
                    sp -= 2;
                    Address(stack[sp]).Store(Address(stack[sp + 1]).Load());
                    break;
                case ILOpCode.Initobj:
                    Address(stack[--sp]).Store(((CilSlot)op.Operand!).Default());
                    break;
                case ILOpCode.Ldfld:
                    stack[sp - 1] = Instance(stack[sp - 1], (CilField)op.Operand!).Fields[((CilField)op.Operand!).Index];
                    break;
                case ILOpCode.Ldflda:
                    var holder = Instance(stack[sp - 1], (CilField)op.Operand!);
                    stack[sp - 1] = CilValue.Addr(new CilAddress(holder.Fields, ((CilField)op.Operand!).Index, ((CilField)op.Operand!).Slot));
                    break;
                case ILOpCode.Stfld:
                    sp -= 2;
                    var field = (CilField)op.Operand!;
                    Instance(stack[sp], field).Fields[field.Index] = field.Slot.Store(stack[sp + 1]);
                    break;
                case ILOpCode.Ldsfld:
                    stack[sp++] = op.Operand is CilBinding binding ? binding.Function(new CilCall(this, [])) : Statics((CilField)op.Operand!)[((CilField)op.Operand!).Index];
                    break;
                case ILOpCode.Ldsflda:
                    var staticField = (CilField)op.Operand!;
                    stack[sp++] = CilValue.Addr(new CilAddress(Statics(staticField), staticField.Index, staticField.Slot));
                    break;
                case ILOpCode.Stsfld:
                    var target = (CilField)op.Operand!;
                    Statics(target)[target.Index] = target.Slot.Store(stack[--sp]);
                    break;
                case ILOpCode.Box:
                    stack[sp - 1] = Box((CilSlot)op.Operand!, stack[sp - 1]);
                    break;
                case ILOpCode.Unbox_any:
                    stack[sp - 1] = UnboxAny((CilSlot)op.Operand!, stack[sp - 1]);
                    break;
                case ILOpCode.Unbox:
                    var unboxed = UnboxAny((CilSlot)op.Operand!, stack[sp - 1]);
                    stack[sp - 1] = CilValue.Addr(new CilAddress([((CilSlot)op.Operand!).Kind == CilSlotKind.Struct ? stack[sp - 1] : unboxed], 0, (CilSlot)op.Operand!));
                    break;
                case ILOpCode.Castclass:
                    var cast = CilSlot.Reference(stack[sp - 1]);
                    if (cast is not null && !((CilSlot)op.Operand!).IsInstance(cast))
                    {
                        throw CilFault.InvalidCast(cast, ((CilSlot)op.Operand!).Name);
                    }

                    break;
                case ILOpCode.Isinst:
                    stack[sp - 1] = ((CilSlot)op.Operand!).IsInstance(CilSlot.Reference(stack[sp - 1])) ? stack[sp - 1] : CilValue.Null;
                    break;
                case ILOpCode.Newarr:
                    stack[sp - 1] = CilValue.Ref(NewArray((CilSlot)op.Operand!, CilSlot.Integer(stack[sp - 1])));
                    break;
                case ILOpCode.Ldlen:
                    stack[sp - 1] = CilValue.I8(Array(stack[sp - 1]).Length);
                    break;
                case ILOpCode.Ldelema:
                    sp--;
                    var elements = Array(stack[sp - 1]);
                    stack[sp - 1] = CilValue.Addr(new CilAddress(elements.Items, Index(elements, stack[sp]), elements.Element));
                    break;
                case (>= ILOpCode.Ldelem_i1 and <= ILOpCode.Ldelem_ref) or ILOpCode.Ldelem:
                    sp--;
                    var source = Array(stack[sp - 1]);
                    stack[sp - 1] = source.Items[Index(source, stack[sp])];
                    break;
                case (>= ILOpCode.Stelem_i and <= ILOpCode.Stelem_ref) or ILOpCode.Stelem:
                    sp -= 3;
                    StoreElement(Array(stack[sp]), stack[sp + 1], stack[sp + 2]);
                    break;
                case ILOpCode.Ldtoken:
                    stack[sp++] = CilValue.Ref(op.Operand);
                    break;
                case ILOpCode.Constrained:
                    constrained = (CilSlot)op.Operand!;
                    continue;
                case ILOpCode.Call or ILOpCode.Callvirt:
                    sp = Invoke(in op, stack, sp, constrained);
                    break;
                case ILOpCode.Newobj:
                    sp = New(in op, stack, sp);
                    break;
                case ILOpCode.Ldftn:
                    stack[sp++] = CilValue.Ref(op.Operand);
                    break;
                case ILOpCode.Ldvirtftn:
                    stack[sp - 1] = VirtualFunction(op.Operand!, stack[sp - 1]);
                    break;
                case ILOpCode.Throw:
                    throw new CilGuestException(CilSlot.Reference(stack[--sp]) as CilObject ?? throw CilFault.NullReference());
                case ILOpCode.Rethrow:
                    throw new CilGuestException(Caught(frame));
                case ILOpCode.Leave:
                    Leave(frame, (int)op.Number);
                    pc = (int)op.Number;
                    sp = 0;
                    break;
                case ILOpCode.Endfinally when mode == CilFrameMode.Finally:
                    return default;
                case ILOpCode.Endfilter when mode == CilFrameMode.Filter:
                    return stack[--sp];
                default:
                    throw CilFault.InvalidProgram($"uses {op.Code}, which the interpreter does not run here");
            }

            constrained = null;
        }
    }

    private CilValue[] Statics(CilField field)
    {
        Initialize(field.DeclaringType);
        return field.DeclaringType.Statics;
    }
}
