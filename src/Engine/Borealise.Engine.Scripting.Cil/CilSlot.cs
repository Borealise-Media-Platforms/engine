// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

namespace Borealise.Engine.Scripting.Cil;

internal enum CilSlotKind : byte
{
    Bool,
    Char,
    I1,
    U1,
    I2,
    U2,
    I4,
    U4,
    I8,
    U8,
    I,
    U,
    R4,
    R8,
    Object,
    Struct,
    /// <summary>A <c>ref</c> parameter or local: it holds an address.</summary>
    Address,
}

/// <summary>
/// The type of a storage location (local, argument, field, array element) or a type operand: how a value is stored
/// (small integers truncated, float32 rounded, guest structs copied) and what a cast or type test checks against.
/// </summary>
internal sealed class CilSlot
{
    private CilSlot(CilSlotKind kind, string name, CilType? guest = null, Type? host = null, CilSlot? element = null)
    {
        (Kind, Name, Guest, Host, Element) = (kind, name, guest, host, element);
    }

    public CilSlotKind Kind { get; }

    /// <summary>The type's full name as signatures spell it (System.Int32, Game.Door, System.String[]).</summary>
    public string Name { get; }

    /// <summary>The guest class, interface or struct, when the type is one.</summary>
    public CilType? Guest { get; }

    /// <summary>The host reference type (System.Object, System.String), when the type is one.</summary>
    public Type? Host { get; }

    /// <summary>The element of an array type.</summary>
    public CilSlot? Element { get; }

    public static CilSlot Boolean { get; } = new(CilSlotKind.Bool, "System.Boolean", host: typeof(bool));
    public static CilSlot Char { get; } = new(CilSlotKind.Char, "System.Char", host: typeof(char));
    public static CilSlot SByte { get; } = new(CilSlotKind.I1, "System.SByte", host: typeof(sbyte));
    public static CilSlot Byte { get; } = new(CilSlotKind.U1, "System.Byte", host: typeof(byte));
    public static CilSlot Int16 { get; } = new(CilSlotKind.I2, "System.Int16", host: typeof(short));
    public static CilSlot UInt16 { get; } = new(CilSlotKind.U2, "System.UInt16", host: typeof(ushort));
    public static CilSlot Int32 { get; } = new(CilSlotKind.I4, "System.Int32", host: typeof(int));
    public static CilSlot UInt32 { get; } = new(CilSlotKind.U4, "System.UInt32", host: typeof(uint));
    public static CilSlot Int64 { get; } = new(CilSlotKind.I8, "System.Int64", host: typeof(long));
    public static CilSlot UInt64 { get; } = new(CilSlotKind.U8, "System.UInt64", host: typeof(ulong));
    public static CilSlot IntPtr { get; } = new(CilSlotKind.I, "System.IntPtr", host: typeof(nint));
    public static CilSlot UIntPtr { get; } = new(CilSlotKind.U, "System.UIntPtr", host: typeof(nuint));
    public static CilSlot Single { get; } = new(CilSlotKind.R4, "System.Single", host: typeof(float));
    public static CilSlot Double { get; } = new(CilSlotKind.R8, "System.Double", host: typeof(double));
    public static CilSlot Object { get; } = new(CilSlotKind.Object, "System.Object", host: typeof(object));
    public static CilSlot String { get; } = new(CilSlotKind.Object, "System.String", host: typeof(string));

    public static CilSlot HostReference(string name, Type host) => new(CilSlotKind.Object, name, host: host);

    /// <summary>An instantiated host generic type (<c>System.Collections.Generic.List`1&lt;System.Int32&gt;</c>).</summary>
    internal static CilSlot HostReference(string name, Type host, CilSlot[] arguments) => new(CilSlotKind.Object, name, host: host) { TypeArguments = arguments };

    /// <summary>The type arguments of an instantiated host generic type, in order.</summary>
    public IReadOnlyList<CilSlot> TypeArguments { get; private init; } = [];

    public static CilSlot GuestType(CilType type) =>
        type.EnumUnderlying ?? new(type.IsValueType ? CilSlotKind.Struct : CilSlotKind.Object, type.FullName, guest: type);

    public static CilSlot ArrayOf(CilSlot element) => new(CilSlotKind.Object, element.Name + "[]", element: element);

    public static CilSlot ByRef(CilSlot element) => new(CilSlotKind.Address, element.Name + "&", element: element);

    public bool IsPrimitive => Kind < CilSlotKind.Object;

    /// <summary>A location's initial value: zero of its kind, null, or a zeroed struct.</summary>
    public CilValue Default() => Kind switch
    {
        CilSlotKind.I8 or CilSlotKind.U8 or CilSlotKind.I or CilSlotKind.U => CilValue.I8(0),
        CilSlotKind.R4 => CilValue.R4(0),
        CilSlotKind.R8 => CilValue.R8(0),
        CilSlotKind.Object or CilSlotKind.Address => CilValue.Null,
        CilSlotKind.Struct => CilValue.Ref(Guest!.NewDefault()),
        _ => CilValue.I4(0),
    };

    /// <summary>The value as the location stores it: truncated, widened, rounded or copied, as a store instruction does.</summary>
    public CilValue Store(CilValue value)
    {
        switch (Kind)
        {
            case CilSlotKind.Bool or CilSlotKind.U1: return CilValue.I4((byte)Integer(value));
            case CilSlotKind.I1: return CilValue.I4((sbyte)Integer(value));
            case CilSlotKind.I2: return CilValue.I4((short)Integer(value));
            case CilSlotKind.U2 or CilSlotKind.Char: return CilValue.I4((ushort)Integer(value));
            case CilSlotKind.I4 or CilSlotKind.U4: return CilValue.I4((int)Integer(value));
            case CilSlotKind.I8 or CilSlotKind.U8 or CilSlotKind.I or CilSlotKind.U:
                return value.Kind == CilKind.Int32 ? CilValue.I8(value.AsInt32) : CilValue.I8(Integer(value));
            case CilSlotKind.R4: return CilValue.R4((float)Float(value));
            case CilSlotKind.R8: return CilValue.R8(Float(value));
            case CilSlotKind.Struct:
                return Reference(value) is CilObject { Type.IsValueType: true } s && s.Type == Guest
                    ? CilValue.Ref(s.Copy())
                    : throw CilFault.InvalidProgram($"stores something other than a {Name} in a {Name} location");
            case CilSlotKind.Address:
                return value.Kind is CilKind.Address or CilKind.Reference ? value : throw CilFault.InvalidProgram($"stores a {value.Kind} in a ref location");
            default:
                return value.Kind == CilKind.Reference ? value : throw CilFault.InvalidProgram($"stores a {value.Kind} in a {Name} location");
        }
    }

    /// <summary>A boxed primitive as the host sees it (<c>box int32</c> gives an <see cref="int"/>).</summary>
    public object Box(CilValue value) => Kind switch
    {
        CilSlotKind.Bool => Integer(value) != 0,
        CilSlotKind.Char => (char)Integer(value),
        CilSlotKind.I1 => (sbyte)Integer(value),
        CilSlotKind.U1 => (byte)Integer(value),
        CilSlotKind.I2 => (short)Integer(value),
        CilSlotKind.U2 => (ushort)Integer(value),
        CilSlotKind.I4 => (int)Integer(value),
        CilSlotKind.U4 => (uint)Integer(value),
        CilSlotKind.I8 => Integer(value),
        CilSlotKind.U8 => (ulong)Integer(value),
        CilSlotKind.I => (nint)Integer(value),
        CilSlotKind.U => (nuint)Integer(value),
        CilSlotKind.R4 => (float)Float(value),
        CilSlotKind.R8 => Float(value),
        _ => throw CilFault.InvalidProgram($"boxes a {Name} as a primitive"),
    };

    /// <summary>A boxed primitive back on the stack; the box must hold exactly this type.</summary>
    public CilValue Unbox(object? boxed) => (Kind, boxed) switch
    {
        (CilSlotKind.Bool, bool b) => CilValue.Bool(b),
        (CilSlotKind.Char, char c) => CilValue.I4(c),
        (CilSlotKind.I1, sbyte v) => CilValue.I4(v),
        (CilSlotKind.U1, byte v) => CilValue.I4(v),
        (CilSlotKind.I2, short v) => CilValue.I4(v),
        (CilSlotKind.U2, ushort v) => CilValue.I4(v),
        (CilSlotKind.I4, int v) => CilValue.I4(v),
        (CilSlotKind.U4, uint v) => CilValue.I4((int)v),
        (CilSlotKind.I8, long v) => CilValue.I8(v),
        (CilSlotKind.U8, ulong v) => CilValue.I8((long)v),
        (CilSlotKind.I, nint v) => CilValue.I8(v),
        (CilSlotKind.U, nuint v) => CilValue.I8((long)v),
        (CilSlotKind.R4, float v) => CilValue.R4(v),
        (CilSlotKind.R8, double v) => CilValue.R8(v),
        (_, null) => throw CilFault.NullReference(),
        _ => throw CilFault.InvalidCast(boxed, Name),
    };

    /// <summary>Whether a reference is an instance of this type (castclass, isinst, array covariance).</summary>
    public bool IsInstance(object? value)
    {
        if (value is null)
        {
            return false;
        }

        if (Guest is not null)
        {
            return value is CilObject o ? o.Type.IsAssignableTo(Guest) : Guest is { IsInterface: true, Definition.IsNil: true } && CilSequences.Implements(value, Guest);
        }

        if (Element is not null)
        {
            return value is CilArray array && array.Element.IsAssignableTo(Element);
        }

        return Host == typeof(object)
            || (Host is not null && Host.IsInstanceOfType(value) && value is not CilObject && (value is not ICilTyped typed || typed.TypeName == Name));
    }

    private bool IsAssignableTo(CilSlot target)
    {
        if (ReferenceEquals(this, target) || Name == target.Name)
        {
            return true;
        }

        if (Kind != CilSlotKind.Object || target.Kind != CilSlotKind.Object)
        {
            return false;
        }

        return target.Host == typeof(object)
            || (Guest is not null && target.Guest is not null && Guest.IsAssignableTo(target.Guest))
            || (Element is not null && target.Element is not null && Element.IsAssignableTo(target.Element));
    }

    internal static long Integer(CilValue value) => value.Kind switch
    {
        CilKind.Int32 => value.AsInt32,
        CilKind.Int64 => value.AsInt64,
        _ => throw CilFault.InvalidProgram($"uses a {value.Kind} as an integer"),
    };

    internal static double Float(CilValue value) => value.Kind is CilKind.Float or CilKind.Float32
        ? value.AsDouble
        : throw CilFault.InvalidProgram($"uses a {value.Kind} as a float");

    internal static object? Reference(CilValue value) => value.Kind == CilKind.Reference
        ? value.Reference
        : throw CilFault.InvalidProgram($"uses a {value.Kind} as a reference");

    public override string ToString() => Name;
}
