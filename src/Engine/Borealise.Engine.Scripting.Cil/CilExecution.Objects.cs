// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

using System.Reflection.Metadata;
using System.Runtime.CompilerServices;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>Objects, arrays, boxing and calls: guest methods directly, host methods through their bindings.</summary>
internal sealed partial class CilExecution
{
    private static CilAddress Address(CilValue value) => value.Kind == CilKind.Address
        ? value.AsAddress
        : throw CilFault.InvalidProgram($"uses a {value.Kind} as an address");

    /// <summary>The object (or struct) a field is read from; it must be of the field's type, so no field reads another's.</summary>
    private static CilObject Instance(CilValue value, CilField field)
    {
        var target = value.Kind == CilKind.Address ? value.AsAddress.Load().Reference : CilSlot.Reference(value);
        return target switch
        {
            null => throw CilFault.NullReference(),
            CilObject o when o.Type == field.DeclaringType || o.Type.IsAssignableTo(field.DeclaringType) => o,
            _ => throw CilFault.InvalidProgram($"reads {field} from a {CilFault.Describe(target)}"),
        };
    }

    private static CilValue Box(CilSlot slot, CilValue value) => slot.Kind switch
    {
        CilSlotKind.Struct => CilValue.Ref(((CilObject)CilSlot.Reference(value)!).Copy()),
        CilSlotKind.Object => value,
        _ => CilValue.Ref(slot.Box(value)),
    };

    private static CilValue UnboxAny(CilSlot slot, CilValue value)
    {
        var boxed = CilSlot.Reference(value);
        switch (slot.Kind)
        {
            case CilSlotKind.Object:
                return boxed is null || slot.IsInstance(boxed) ? value : throw CilFault.InvalidCast(boxed, slot.Name);
            case CilSlotKind.Struct:
                return boxed is CilObject o && o.Type == slot.Guest
                    ? CilValue.Ref(o.Copy())
                    : throw (boxed is null ? CilFault.NullReference() : CilFault.InvalidCast(boxed, slot.Name));
            default:
                return slot.Unbox(boxed);
        }
    }

    private CilArray NewArray(CilSlot element, long length)
    {
        if (length < 0)
        {
            throw new OverflowException("Arithmetic operation resulted in an overflow.");
        }

        if (length > limits.MaxArrayLength)
        {
            throw CilFault.Budget($"An array of {length} elements (at most {limits.MaxArrayLength}).");
        }

        Charge(length + 1);
        var items = new CilValue[length];
        var initial = element.Default();
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = element.Kind == CilSlotKind.Struct ? element.Default() : initial;
        }

        return new CilArray(element, items);
    }

    private static CilArray Array(CilValue value) => CilSlot.Reference(value) switch
    {
        CilArray array => array,
        null => throw CilFault.NullReference(),
        var other => throw CilFault.InvalidProgram($"indexes a {CilFault.Describe(other)} as an array"),
    };

    private static int Index(CilArray array, CilValue index)
    {
        var i = CilSlot.Integer(index);
        return (ulong)i < (ulong)array.Length ? (int)i : throw CilFault.IndexOutOfRange();
    }

    private static void StoreElement(CilArray array, CilValue index, CilValue value)
    {
        var i = Index(array, index);
        if (array.Element.Kind == CilSlotKind.Object && value.Kind == CilKind.Reference && value.Reference is { } item && !array.Element.IsInstance(item))
        {
            throw new CilRuntimeException(CilFaultKind.InvalidCast, $"Attempted to store a {CilFault.Describe(item)} in a {array.Element.Name}[].");
        }

        array.Items[i] = array.Element.Store(value);
    }

    /// <summary>call and callvirt: pops the arguments, dispatches, pushes the result; returns the new stack pointer.</summary>
    private int Invoke(in CilInstruction op, CilValue[] stack, int sp, CilSlot? constrained)
    {
        if (op.Operand is CilHostCall host)
        {
            sp -= host.ArgumentCount;
            var values = stack.AsSpan(sp, host.ArgumentCount).ToArray();
            var result = CallHost(host, values, op.Code == ILOpCode.Callvirt, constrained);
            if (host.Returns)
            {
                stack[sp++] = result;
            }

            return sp;
        }

        var method = (CilMethod)op.Operand!;
        sp -= method.ArgumentCount;
        var arguments = new CilValue[method.ArgumentCount];
        var first = method.IsStatic ? 0 : 1;
        for (var i = 0; i < arguments.Length; i++)
        {
            arguments[i] = i < first ? stack[sp] : method.ParameterSlots[i - first].Store(stack[sp + i]);
        }

        if (!method.IsStatic)
        {
            if (constrained is { Kind: not CilSlotKind.Struct })
            {
                arguments[0] = Address(arguments[0]).Load(); // a reference type behind the pointer: call it as usual
            }

            if (method.Native is null && method.DeclaringType.Definition.IsNil && Target(arguments[0]) is var self and not CilObject && (self is not null || method.Name == "Dispose"))
            {
                var given = OnHost(method, self);
                if (method.Return is not null)
                {
                    stack[sp++] = given;
                }

                return sp;
            }

            if (op.Code == ILOpCode.Callvirt && method.IsVirtual)
            {
                method = Resolve(method, Receiver(arguments[0]));
            }
        }

        var value = Call(method, arguments);
        if (method.Return is not null)
        {
            stack[sp++] = value;
        }

        return sp;
    }

    /// <summary>A method of a built-in interface on a host object: foreach over a list, an array or a query held as an IEnumerable&lt;T&gt;.</summary>
    private CilValue OnHost(CilMethod method, object? target)
    {
        try
        {
            switch (method.Name)
            {
                case "Dispose":
                    (target as CilWalk)?.Dispose(this);
                    return default;
                case "GetEnumerator" when target is not null && CilSequences.ElementOf(target) is { } element:
                    Charge(1);
                    return CilValue.Ref(new CilSequenceWalk(this, target, element));
                case "MoveNext" when target is CilWalk walk:
                    return CilValue.Bool(walk.MoveNext(this));
                case "get_Current" when target is CilWalk walk:
                    return method.Return == CilSlot.Object ? Box(walk.Element, walk.Current) : walk.Current;
                default:
                    throw CilFault.InvalidProgram($"calls {method} on a {CilFault.Describe(target)}");
            }
        }
        catch (Exception exception) when (Refusal(exception) is { } refusal)
        {
            throw refusal;
        }
    }

    private static object? Target(CilValue self) => self.Kind == CilKind.Address ? self.AsAddress.Load().Reference : CilSlot.Reference(self);

    private static CilType Receiver(CilValue self)
    {
        var target = Target(self);
        return target switch
        {
            CilObject o => o.Type,
            null => throw CilFault.NullReference(),
            _ => throw CilFault.InvalidProgram($"calls a guest method on a {CilFault.Describe(target)}"),
        };
    }

    /// <summary>The implementation of a virtual or interface method for the receiver's type.</summary>
    private static CilMethod Resolve(CilMethod method, CilType runtime)
    {
        if (!runtime.IsAssignableTo(method.DeclaringType))
        {
            throw CilFault.InvalidCast(runtime.FullName, method.DeclaringType.FullName);
        }

        if (!method.DeclaringType.IsInterface)
        {
            return runtime.VirtualTable.GetValueOrDefault(method.Slot, method);
        }

        var implementation = runtime.VirtualTable.GetValueOrDefault(method) ?? throw CilFault.InvalidCast(runtime.FullName, method.DeclaringType.FullName);
        return implementation.IsVirtual && !implementation.DeclaringType.IsInterface
            ? runtime.VirtualTable.GetValueOrDefault(implementation.Slot, implementation)
            : implementation;
    }

    private CilValue CallHost(CilHostCall host, CilValue[] values, bool isVirtual, CilSlot? constrained)
    {
        if (constrained is null && !HasAddress(values) && (!host.HasThis || values[0].Reference is not (null or CilObject)))
        {
            return Host(host, values); // a host object or a static method, plain values: most calls of the game's API
        }

        var self = host.HasThis ? values[0] : default;
        if (host.HasThis)
        {
            if (constrained is { IsPrimitive: true })
            {
                values[0] = CilValue.Ref(constrained.Box(Address(self).Load())); // a primitive's Object method sees it boxed
            }

            if (isVirtual && values[0].Kind == CilKind.Reference && values[0].Reference is null)
            {
                throw CilFault.NullReference();
            }
        }

        var raw = HasAddress(values) ? (CilValue[])values.Clone() : null;
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = values[i].Kind == CilKind.Address ? values[i].AsAddress.Load() : values[i];
        }

        if (host.HasThis && self.Kind == CilKind.Address && host.Key.StartsWith(".ctor(", StringComparison.Ordinal))
        {
            self.AsAddress.Store(Host(host, values[1..])); // a host struct built in place (a span over a local)
            return default;
        }

        if (host.HasThis && isVirtual && values[0].Reference is CilObject o && o.Type.HostOverrides.TryGetValue(host.Key, out var guest))
        {
            values[0] = o.Type.IsValueType ? (self.Kind == CilKind.Address ? self : Boxed(o)) : values[0];
            return Call(guest, values);
        }

        return Host(host, values, raw);
    }

    private static bool HasAddress(CilValue[] values)
    {
        foreach (ref readonly var value in values.AsSpan())
        {
            if (value.Kind == CilKind.Address)
            {
                return true;
            }
        }

        return false;
    }

    private CilValue Host(CilHostCall host, CilValue[] values, CilValue[]? raw = null)
    {
        try
        {
            return host.Binding.Function(new CilCall(this, values, raw, host));
        }
        catch (Exception exception) when (Refusal(exception) is { } refusal)
        {
            throw refusal;
        }
    }

    /// <summary>The host's own refusals (an empty queue, a missing key) reach the guest as the exceptions the runtime throws; null: not one.</summary>
    private static Exception? Refusal(Exception exception)
    {
        if (exception is ArgumentException)
        {
            return new CilRuntimeException(CilFaultKind.Argument, exception.Message, exception);
        }

        var type = exception switch
        {
            KeyNotFoundException => "System.Collections.Generic.KeyNotFoundException",
            FormatException => "System.FormatException",
            InvalidOperationException => "System.InvalidOperationException",
            _ => null,
        };
        return type is null ? null : new CilGuestException(CilBuiltins.Create(type, exception.Message));
    }

    /// <summary>An address of a boxed struct, the <c>this</c> its methods take.</summary>
    private static CilValue Boxed(CilObject value) => CilValue.Addr(new CilAddress([CilValue.Ref(value)], 0, CilSlot.GuestType(value.Type)));

    private int New(in CilInstruction op, CilValue[] stack, int sp)
    {
        if (op.Operand is CilHostCall host)
        {
            sp -= host.ArgumentCount - 1;
            var values = stack.AsSpan(sp, host.ArgumentCount - 1).ToArray();
            stack[sp++] = host.DeclaringType == "System.Object"
                ? CilValue.Ref(new object())
                : CallHost(host with { HasThis = false }, values, isVirtual: false, constrained: null);
            return sp;
        }

        var constructor = (CilMethod)op.Operand!;
        if (constructor.Name != ".ctor" || constructor.IsStatic)
        {
            throw CilFault.InvalidProgram($"creates an object with {constructor}");
        }

        var type = constructor.DeclaringType;
        Initialize(type);
        Charge(type.InstanceFields.Count + 1);
        sp -= constructor.ArgumentCount - 1;
        var arguments = new CilValue[constructor.ArgumentCount];
        for (var i = 1; i < arguments.Length; i++)
        {
            arguments[i] = constructor.ParameterSlots[i - 1].Store(stack[sp + i - 1]);
        }

        var created = type.NewDefault();
        arguments[0] = type.IsValueType ? Boxed(created) : CilValue.Ref(created);
        Call(constructor, arguments);
        stack[sp++] = CilValue.Ref(created);
        return sp;
    }

    /// <summary>What ToString gives: a guest override, the type's name, or a host value with the invariant culture.</summary>
    public string? Display(CilValue value)
    {
        switch (value.Kind)
        {
            case CilKind.Int32: return value.AsInt32.ToString(System.Globalization.CultureInfo.InvariantCulture);
            case CilKind.Int64: return value.AsInt64.ToString(System.Globalization.CultureInfo.InvariantCulture);
            case CilKind.Float: return value.AsDouble.ToString(System.Globalization.CultureInfo.InvariantCulture);
            case CilKind.Float32: return ((float)value.AsDouble).ToString(System.Globalization.CultureInfo.InvariantCulture);
            case CilKind.Address: return Display(value.AsAddress.Load());
        }

        return value.Reference switch
        {
            null => null,
            string s => s,
            CilObject o when o.Type.HostOverrides.TryGetValue("ToString()", out var method) => (string?)CilSlot.Reference(Call(method, [This(o)])),
            CilObject o => o.Type.FullName,
            CilArray a => a.Element.Name + "[]",
            IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
            var other => other.ToString(),
        };
    }

    public bool ValueEquals(object? left, object? right)
    {
        if (left is CilObject o)
        {
            if (o.Type.HostOverrides.TryGetValue("Equals(System.Object)", out var method))
            {
                return IsTrue(Call(method, [This(o), CilValue.Ref(right)]));
            }

            return o.Type.IsValueType
                ? right is CilObject r && r.Type == o.Type && o.Fields.AsSpan().SequenceEqual(r.Fields, new FieldComparer(this))
                : ReferenceEquals(left, right);
        }

        return Equals(left, right);
    }

    public int HashCode(object value)
    {
        if (value is CilObject o && o.Type.HostOverrides.TryGetValue("GetHashCode()", out var method))
        {
            return Call(method, [This(o)]).AsInt32;
        }

        return value switch
        {
            string s => StableHash(s), // string.GetHashCode differs per process; scripts on different machines must agree
            CilObject { Type.IsValueType: true } v => v.Fields.Aggregate(17, (h, f) => unchecked((h * 31) + (f.Reference is { } r ? HashCode(r) : f.GetHashCode()))),
            CilObject or CilArray => RuntimeHelpers.GetHashCode(value),
            _ => value.GetHashCode(),
        };
    }

    internal static CilValue This(CilObject o) => o.Type.IsValueType ? Boxed(o) : CilValue.Ref(o);

    private static int StableHash(string text)
    {
        var hash = 2166136261u;
        foreach (var c in text)
        {
            hash = (hash ^ c) * 16777619u;
        }

        return (int)hash;
    }

    private sealed class FieldComparer(CilExecution execution) : IEqualityComparer<CilValue>
    {
        public bool Equals(CilValue x, CilValue y) => x.Kind == CilKind.Reference && y.Kind == CilKind.Reference
            ? execution.ValueEquals(x.Reference, y.Reference)
            : x.Equals(y);

        public int GetHashCode(CilValue obj) => obj.GetHashCode();
    }
}
