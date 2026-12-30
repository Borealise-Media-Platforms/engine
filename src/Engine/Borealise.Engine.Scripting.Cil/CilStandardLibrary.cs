// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

using System.Buffers.Binary;
using System.Globalization;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// The host members of <see cref="CilHost.Standard"/>. Text is ordinal and numbers format with the invariant culture,
/// so a script gives the same strings on every player's machine.
/// </summary>
internal static partial class CilStandardLibrary
{
    private const string D = "System.Double";
    private const string F = "System.Single";
    private const string I = "System.Int32";
    private const string L = "System.Int64";
    private const string S = "System.String";
    private const string O = "System.Object";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static CilHost Add(CilHost host)
    {
        AddObject(host);
        AddStrings(host);
        AddFormatting(host);
        AddMath(host);
        AddCharSpans(host);
        AddComparisons(host);
        AddDelegates(host);
        AddCollections(host);
        AddLinq(host);
        AddComparers(host);
        AddTasks(host);
        host.Method("System.Array::Empty``1()", c => CilValue.Ref(new CilArray(c.MethodArguments[0], []))); // an empty params array
        host.Method("System.Environment::get_CurrentManagedThreadId()", _ => CilValue.I4(1)); // iterators ask; a module has one thread
        AddInterpolation(host);
        host.Method("System.Threading.Monitor::Enter(System.Object,System.Boolean&)", c => { c.Object(0); c.Store(1, CilValue.Bool(true)); return default; })
            .Method("System.Threading.Monitor::Exit(System.Object)", c => { c.Object(0); return default; }); // one thread: lock only marks the block
        host.Method("System.Runtime.CompilerServices.RuntimeHelpers::InitializeArray(System.Array,System.RuntimeFieldHandle)", InitializeArray);
        return host;
    }

    private static void AddObject(CilHost host) => host
        .Method($"{O}::.ctor()", _ => default)
        .Method($"{O}::ToString()", c => c.Return(c.Display(c[0]) ?? ""))
        .Method($"{O}::Equals({O})", c => CilValue.Bool(c.ValueEquals(c.Object(0), CilSlot.Reference(c[1]))))
        .Method($"{O}::GetHashCode()", c => CilValue.I4(c.HashCode(c.Object(0))))
        .Method($"{O}::Equals({O},{O})", c => CilValue.Bool(c.ValueEquals(CilSlot.Reference(c[0]), CilSlot.Reference(c[1]))))
        .Method($"{O}::ReferenceEquals({O},{O})", c => CilValue.Bool(ReferenceEquals(CilSlot.Reference(c[0]), CilSlot.Reference(c[1]))));

    private static void AddStrings(CilHost host) => host
        .StaticField($"{S}::Empty", () => CilValue.Ref(""))
        .Method($"{S}::get_Length()", c => CilValue.I4(Text(c, 0).Length))
        .Method($"{S}::get_Chars({I})", c => Text(c, 0) is var s && (uint)c.Int32(1) < (uint)s.Length ? CilValue.I4(s[c.Int32(1)]) : throw CilFault.IndexOutOfRange())
        .Method($"{S}::Concat({S},{S})", c => c.Return(string.Concat(c.String(0), c.String(1))))
        .Method($"{S}::Concat({S},{S},{S})", c => c.Return(string.Concat(c.String(0), c.String(1), c.String(2))))
        .Method($"{S}::Concat({S},{S},{S},{S})", c => c.Return(string.Concat(c.String(0), c.String(1), c.String(2), c.String(3))))
        .Method($"{S}::Concat({O},{O})", c => c.Return(string.Concat(c.Display(c[0]), c.Display(c[1]))))
        .Method($"{S}::Concat({O},{O},{O})", c => c.Return(string.Concat(c.Display(c[0]), c.Display(c[1]), c.Display(c[2]))))
        .Method($"{S}::Concat({S}[])", c => c.Return(string.Concat(Items(c, 0).Select(v => (string?)CilSlot.Reference(v)))))
        .Method($"{S}::Concat({O}[])", c => ConcatAll(c))
        .Method($"{S}::Join({S},{S}[])", c => c.Return(string.Join(c.String(0), Items(c, 1).Select(v => (string?)CilSlot.Reference(v)))))
        .Method($"{S}::op_Equality({S},{S})", c => CilValue.Bool(string.Equals(c.String(0), c.String(1), StringComparison.Ordinal)))
        .Method($"{S}::op_Inequality({S},{S})", c => CilValue.Bool(!string.Equals(c.String(0), c.String(1), StringComparison.Ordinal)))
        .Method($"{S}::Equals({S})", c => CilValue.Bool(string.Equals(Text(c, 0), c.String(1), StringComparison.Ordinal)))
        .Method($"{S}::CompareOrdinal({S},{S})", c => CilValue.I4(string.CompareOrdinal(c.String(0), c.String(1))))
        .Method($"{S}::IsNullOrEmpty({S})", c => CilValue.Bool(string.IsNullOrEmpty(c.String(0))))
        .Method($"{S}::IsNullOrWhiteSpace({S})", c => CilValue.Bool(string.IsNullOrWhiteSpace(c.String(0))))
        .Method($"{S}::Substring({I})", c => c.Return(Text(c, 0).Substring(c.Int32(1))))
        .Method($"{S}::Substring({I},{I})", c => c.Return(Text(c, 0).Substring(c.Int32(1), c.Int32(2))))
        .Method($"{S}::Contains({S})", c => CilValue.Bool(Text(c, 0).Contains(Text(c, 1), StringComparison.Ordinal)))
        .Method($"{S}::Contains(System.Char)", c => CilValue.Bool(Text(c, 0).Contains((char)c.Int32(1))))
        .Method($"{S}::IndexOf(System.Char)", c => CilValue.I4(Text(c, 0).IndexOf((char)c.Int32(1))))
        .Method($"{S}::IndexOf({S})", c => CilValue.I4(Text(c, 0).IndexOf(Text(c, 1), StringComparison.Ordinal)))
        .Method($"{S}::StartsWith({S})", c => CilValue.Bool(Text(c, 0).StartsWith(Text(c, 1), StringComparison.Ordinal)))
        .Method($"{S}::EndsWith({S})", c => CilValue.Bool(Text(c, 0).EndsWith(Text(c, 1), StringComparison.Ordinal)))
        .Method($"{S}::ToUpperInvariant()", c => c.Return(Text(c, 0).ToUpperInvariant()))
        .Method($"{S}::ToLowerInvariant()", c => c.Return(Text(c, 0).ToLowerInvariant()))
        .Method($"{S}::Trim()", c => c.Return(Text(c, 0).Trim()))
        .Method($"{S}::Replace({S},{S})", c => c.Return(Text(c, 0).Replace(Text(c, 1), c.String(2), StringComparison.Ordinal)))
        .Method($"{S}::Replace(System.Char,System.Char)", c => c.Return(Text(c, 0).Replace((char)c.Int32(1), (char)c.Int32(2))))
        .Method($"{S}::PadLeft({I})", c => c.Return(Text(c, 0).PadLeft(Width(c, 1))))
        .Method($"{S}::PadRight({I})", c => c.Return(Text(c, 0).PadRight(Width(c, 1))));

    /// <summary>
    /// <c>text + c</c> compiles to string.Concat over ReadOnlySpan&lt;char&gt;; such a span is held as the string it views.
    /// </summary>
    /// <summary>
    /// IComparable&lt;T&gt; and IEquatable&lt;T&gt; of primitives and strings, which generic code calls through constraints.
    /// Strings compare ordinally, as everywhere in the sandbox.
    /// </summary>
    private static void AddComparisons(CilHost host)
    {
        host.Type("System.IComparable`1", typeof(IComparable))
            .Type("System.IEquatable`1", typeof(IComparable))
            .Method("System.IComparable`1::CompareTo(!0)", c => CilValue.I4(Compare(c.Object(0), CilCall.AsObject(c[1], c.Type!.TypeArguments[0]))))
            .Method("System.String::CompareTo(System.String)", c => CilValue.I4(Compare(c.Object(0), c.String(1))));
        foreach (var slot in new[] { CilSlot.Boolean, CilSlot.Char, CilSlot.SByte, CilSlot.Byte, CilSlot.Int16, CilSlot.UInt16, CilSlot.Int32, CilSlot.UInt32, CilSlot.Int64, CilSlot.UInt64, CilSlot.Single, CilSlot.Double })
        {
            host.Method($"{slot.Name}::CompareTo({slot.Name})", c => CilValue.I4(Compare(Primitive(c[0], slot), slot.Box(c[1]))))
                .Method($"{slot.Name}::Equals({slot.Name})", c => CilValue.Bool(Primitive(c[0], slot).Equals(slot.Box(c[1]))));
        }

        host.Method("System.IEquatable`1::Equals(!0)", c => CilValue.Bool(c.Object(0).Equals(CilCall.AsObject(c[1], c.Type!.TypeArguments[0]))));
    }

    /// <summary>The primitive a method runs on: by value, or boxed when called through a constraint.</summary>
    private static object Primitive(CilValue self, CilSlot slot) => self.Kind == CilKind.Reference ? self.Reference ?? throw CilFault.NullReference() : slot.Box(self);

    private static int Compare(object self, object? other) => (self, other) switch
    {
        (string a, _) => string.CompareOrdinal(a, other as string),
        (IComparable a, _) when other is null || a.GetType() == other.GetType() => a.CompareTo(other),
        _ => throw CilFault.InvalidCast(other, self.GetType().FullName!),
    };

    /// <summary>Action, Func, Predicate and Comparison; combining delegates, as events do (with Interlocked, as the compiler writes them).</summary>
    private static void AddDelegates(CilHost host)
    {
        host.Delegate("System.Action", 0);
        for (var arity = 1; arity <= 8; arity++)
        {
            host.Delegate($"System.Action`{arity}", arity).Delegate($"System.Func`{arity}", arity - 1);
        }

        host.Delegate("System.Func`9", 8).Delegate("System.Predicate`1", 1).Delegate("System.Comparison`1", 2)
            .Type("System.Delegate", typeof(CilCallback))
            .Type("System.MulticastDelegate", typeof(CilCallback))
            .Method("System.Delegate::Combine(System.Delegate,System.Delegate)", c => CilValue.Ref(CilCallback.Combine(Callback(c, 0), Callback(c, 1))))
            .Method("System.Delegate::Remove(System.Delegate,System.Delegate)", c => CilValue.Ref(CilCallback.Remove(Callback(c, 0), Callback(c, 1))))
            .Method("System.Delegate::op_Equality(System.Delegate,System.Delegate)", c => CilValue.Bool(CilCallback.Same(Callback(c, 0), Callback(c, 1))))
            .Method("System.Delegate::op_Inequality(System.Delegate,System.Delegate)", c => CilValue.Bool(!CilCallback.Same(Callback(c, 0), Callback(c, 1))))
            .Method("System.Threading.Interlocked::CompareExchange``1(!!0&,!!0,!!0)", CompareExchange);
    }

    private static CilCallback? Callback(CilCall call, int index) => CilSlot.Reference(call[index]) switch
    {
        null => null,
        CilCallback callback => callback,
        var other => throw CilFault.InvalidCast(other, "System.Delegate"),
    };

    /// <summary>One thread, so it only compares and stores; for references, as events use it.</summary>
    private static CilValue CompareExchange(CilCall call)
    {
        if (call.MethodArguments[0].Kind != CilSlotKind.Object)
        {
            throw CilFault.InvalidProgram("calls Interlocked.CompareExchange<T> with a value type");
        }

        var current = call[0];
        if (ReferenceEquals(CilSlot.Reference(current), CilSlot.Reference(call[2])))
        {
            call.Store(0, call[1]);
        }

        return current;
    }

    private static void AddCharSpans(CilHost host)
    {
        const string Span = "System.ReadOnlySpan`1<System.Char>";
        host.Type(Span, typeof(string))
            .Method($"{S}::op_Implicit({S})", c => CilValue.Ref(c.String(0) ?? ""))
            .Method($"{Span}::.ctor(!0&)", c => c.Return(((char)c.Int32(0)).ToString()))
            .Method($"{S}::Concat({Span},{Span})", c => c.Return(string.Concat(c.String(0), c.String(1))))
            .Method($"{S}::Concat({Span},{Span},{Span})", c => c.Return(string.Concat(c.String(0), c.String(1), c.String(2))))
            .Method($"{S}::Concat({Span},{Span},{Span},{Span})", c => c.Return(string.Concat(c.String(0), c.String(1), c.String(2), c.String(3))));
    }

    private static void AddFormatting(CilHost host) => host
        .Method($"{I}::ToString()", c => c.Return(c.Int32(0).ToString(Invariant)))
        .Method($"{L}::ToString()", c => c.Return(c.Int64(0).ToString(Invariant)))
        .Method($"{D}::ToString()", c => c.Return(c.Double(0).ToString(Invariant)))
        .Method($"{F}::ToString()", c => c.Return(((float)c.Double(0)).ToString(Invariant)))
        .Method("System.Byte::ToString()", c => c.Return(((byte)c.Int32(0)).ToString(Invariant)))
        .Method("System.SByte::ToString()", c => c.Return(((sbyte)c.Int32(0)).ToString(Invariant)))
        .Method("System.Int16::ToString()", c => c.Return(((short)c.Int32(0)).ToString(Invariant)))
        .Method("System.UInt16::ToString()", c => c.Return(((ushort)c.Int32(0)).ToString(Invariant)))
        .Method("System.UInt32::ToString()", c => c.Return(((uint)c.Int32(0)).ToString(Invariant)))
        .Method("System.UInt64::ToString()", c => c.Return(((ulong)c.Int64(0)).ToString(Invariant)))
        .Method("System.Boolean::ToString()", c => c.Return(c.Int32(0) != 0 ? bool.TrueString : bool.FalseString))
        .Method("System.Char::ToString()", c => c.Return(((char)c.Int32(0)).ToString()))
        .Method($"{D}::IsNaN({D})", c => CilValue.Bool(double.IsNaN(c.Double(0))))
        .Method($"{D}::IsFinite({D})", c => CilValue.Bool(double.IsFinite(c.Double(0))))
        .Method($"{F}::IsNaN({F})", c => CilValue.Bool(float.IsNaN((float)c.Double(0))))
        .Method($"{F}::IsFinite({F})", c => CilValue.Bool(float.IsFinite((float)c.Double(0))))
        .Method("System.Char::IsDigit(System.Char)", c => CilValue.Bool(char.IsDigit((char)c.Int32(0))))
        .Method("System.Char::IsLetter(System.Char)", c => CilValue.Bool(char.IsLetter((char)c.Int32(0))))
        .Method("System.Char::IsWhiteSpace(System.Char)", c => CilValue.Bool(char.IsWhiteSpace((char)c.Int32(0))));

    private static void AddMath(CilHost host)
    {
        foreach (var (name, function) in new (string, Func<double, double>)[]
                 {
                     ("Abs", Math.Abs), ("Sqrt", Math.Sqrt), ("Sin", Math.Sin), ("Cos", Math.Cos), ("Tan", Math.Tan),
                     ("Asin", Math.Asin), ("Acos", Math.Acos), ("Atan", Math.Atan), ("Exp", Math.Exp), ("Log", Math.Log),
                     ("Log10", Math.Log10), ("Floor", Math.Floor), ("Ceiling", Math.Ceiling), ("Round", Math.Round),
                     ("Truncate", Math.Truncate),
                 })
        {
            host.Method($"System.Math::{name}({D})", c => CilValue.R8(function(c.Double(0))));
        }

        foreach (var (name, function) in new (string, Func<float, float>)[]
                 {
                     ("Abs", MathF.Abs), ("Sqrt", MathF.Sqrt), ("Sin", MathF.Sin), ("Cos", MathF.Cos), ("Tan", MathF.Tan),
                     ("Floor", MathF.Floor), ("Ceiling", MathF.Ceiling), ("Round", MathF.Round),
                 })
        {
            host.Method($"System.MathF::{name}({F})", c => CilValue.R4(function((float)c.Double(0))));
        }

        host.Method($"System.Math::Abs({F})", c => CilValue.R4(Math.Abs((float)c.Double(0))))
            .Method($"System.Math::Pow({D},{D})", c => CilValue.R8(Math.Pow(c.Double(0), c.Double(1))))
            .Method($"System.Math::Atan2({D},{D})", c => CilValue.R8(Math.Atan2(c.Double(0), c.Double(1))))
            .Method($"System.MathF::Pow({F},{F})", c => CilValue.R4(MathF.Pow((float)c.Double(0), (float)c.Double(1))))
            .Method($"System.MathF::Atan2({F},{F})", c => CilValue.R4(MathF.Atan2((float)c.Double(0), (float)c.Double(1))))
            .Method($"System.Math::Sign({D})", c => CilValue.I4(Math.Sign(c.Double(0))))
            .Method($"System.Math::Sign({I})", c => CilValue.I4(Math.Sign(c.Int32(0))))
            .Method($"System.Math::Abs({I})", c => CilValue.I4(Math.Abs(c.Int32(0))))
            .Method($"System.Math::Abs({L})", c => CilValue.I8(Math.Abs(c.Int64(0))))
            .Method($"System.Math::Min({I},{I})", c => CilValue.I4(Math.Min(c.Int32(0), c.Int32(1))))
            .Method($"System.Math::Max({I},{I})", c => CilValue.I4(Math.Max(c.Int32(0), c.Int32(1))))
            .Method($"System.Math::Min({L},{L})", c => CilValue.I8(Math.Min(c.Int64(0), c.Int64(1))))
            .Method($"System.Math::Max({L},{L})", c => CilValue.I8(Math.Max(c.Int64(0), c.Int64(1))))
            .Method($"System.Math::Min({D},{D})", c => CilValue.R8(Math.Min(c.Double(0), c.Double(1))))
            .Method($"System.Math::Max({D},{D})", c => CilValue.R8(Math.Max(c.Double(0), c.Double(1))))
            .Method($"System.Math::Min({F},{F})", c => CilValue.R4(Math.Min((float)c.Double(0), (float)c.Double(1))))
            .Method($"System.Math::Max({F},{F})", c => CilValue.R4(Math.Max((float)c.Double(0), (float)c.Double(1))))
            .Method($"System.Math::Clamp({I},{I},{I})", c => CilValue.I4(Math.Clamp(c.Int32(0), c.Int32(1), c.Int32(2))))
            .Method($"System.Math::Clamp({D},{D},{D})", c => CilValue.R8(Math.Clamp(c.Double(0), c.Double(1), c.Double(2))))
            .Method($"System.Math::Clamp({F},{F},{F})", c => CilValue.R4(Math.Clamp((float)c.Double(0), (float)c.Double(1), (float)c.Double(2))))
            .StaticField("System.Math::PI", () => CilValue.R8(Math.PI))
            .StaticField("System.MathF::PI", () => CilValue.R4(MathF.PI));
    }

    private static string Text(CilCall call, int index) => call.String(index) ?? throw CilFault.NullReference();

    private static int Width(CilCall call, int index) =>
        call.Int32(index) <= CilLimits.MaxStringLengthCap ? call.Int32(index) : throw CilFault.Budget("The string would be too long.");

    private static CilValue[] Items(CilCall call, int index) => call.Object(index) is CilArray array
        ? array.Items
        : throw CilFault.InvalidCast(call.Object(index), "an array");

    private static CilValue ConcatAll(CilCall call)
    {
        var parts = Items(call, 0);
        var texts = new string?[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            texts[i] = call.Display(parts[i]);
        }

        return call.Return(string.Concat(texts));
    }

    /// <summary><c>new int[] { 1, 2, 3 }</c> of many constants: the compiler packs them in a field's RVA data.</summary>
    private static CilValue InitializeArray(CilCall call)
    {
        if (call.Object(0) is not CilArray array || call.Object(1) is not CilField { Data: { } data })
        {
            throw CilFault.InvalidProgram("initializes an array from something that is not an array initializer");
        }

        var size = array.Element.Kind switch
        {
            CilSlotKind.Bool or CilSlotKind.I1 or CilSlotKind.U1 => 1,
            CilSlotKind.Char or CilSlotKind.I2 or CilSlotKind.U2 => 2,
            CilSlotKind.I4 or CilSlotKind.U4 or CilSlotKind.R4 => 4,
            CilSlotKind.I8 or CilSlotKind.U8 or CilSlotKind.R8 => 8,
            _ => throw CilFault.InvalidProgram($"initializes a {array.Element.Name}[] from constants"),
        };
        if ((long)size * array.Length > data.Length)
        {
            throw CilFault.InvalidProgram("initializes an array from too little data");
        }

        for (var i = 0; i < array.Length; i++)
        {
            var bytes = data.AsSpan(i * size, size);
            array.Items[i] = array.Element.Store(array.Element.Kind switch
            {
                CilSlotKind.R4 => CilValue.R4(BinaryPrimitives.ReadSingleLittleEndian(bytes)),
                CilSlotKind.R8 => CilValue.R8(BinaryPrimitives.ReadDoubleLittleEndian(bytes)),
                _ when size == 8 => CilValue.I8(BinaryPrimitives.ReadInt64LittleEndian(bytes)),
                _ when size == 4 => CilValue.I4(BinaryPrimitives.ReadInt32LittleEndian(bytes)),
                _ when size == 2 => CilValue.I4(BinaryPrimitives.ReadInt16LittleEndian(bytes)),
                _ => CilValue.I4(bytes[0]),
            });
        }

        return default;
    }
}
