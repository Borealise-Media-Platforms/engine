// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// <c>ValueTuple</c> (<c>(string Name, int Points)</c>), made per set of type arguments as a built-in struct with the fields the compiler reads
/// and writes. Up to seven items; the compiler chains longer ones, which are refused.
/// </summary>
internal static class CilTuples
{
    public const string Name = "System.ValueTuple`";

    public const int Most = 7;

    public static bool Is(string definition, int arguments) => arguments is >= 1 and <= Most && definition.Length == Name.Length + 1 && definition.StartsWith(Name, StringComparison.Ordinal);

    /// <summary>The struct, still without its fields: an argument may be a type that is being made (and holds this one).</summary>
    public static CilType Create(string fullName) => new(fullName, isValueType: true, isInterface: false) { Initialized = true, Phase = CilTypePhase.Complete };

    public static void Fill(CilType type, CilSlot[] items)
    {
        for (var i = 0; i < items.Length; i++)
        {
            type.AddField(new CilField(type, $"Item{i + 1}", isStatic: false, items[i]) { Index = i });
        }

        var open = string.Join(",", Enumerable.Range(0, items.Length).Select(i => $"!{i}"));
        var definition = type.FullName[..type.FullName.IndexOf('<', StringComparison.Ordinal)];
        Method(type, ".ctor", $"({open})", items, null, (_, a) =>
        {
            var self = Self(type, a);
            for (var i = 0; i < items.Length; i++)
            {
                self.Fields[i] = items[i].Store(a[i + 1]);
            }

            return default;
        });
        Method(type, "Equals", $"({definition}<{open}>)", [CilSlot.GuestType(type)], CilSlot.Boolean, (e, a) => CilValue.Bool(e.ValueEquals(Self(type, a), a[1].Reference)));
        Method(type, "CompareTo", $"({definition}<{open}>)", [CilSlot.GuestType(type)], CilSlot.Int32, (_, a) => CilValue.I4(CilSequences.Compare(CilSlot.GuestType(type), CilValue.Ref(Self(type, a)), a[1])));
        type.HostOverrides["ToString()"] = Method(type, "ToString", "()", [], CilSlot.String, (e, a) =>
        {
            var self = Self(type, a);
            return CilValue.Ref(e.ChargeString($"({string.Join(", ", items.Select((s, i) => e.Display(s.IsPrimitive ? CilValue.Ref(s.Box(self.Fields[i])) : self.Fields[i])))})"));
        });
    }

    public static CilValue Of(CilType type, params ReadOnlySpan<CilValue> items)
    {
        var made = type.NewDefault();
        for (var i = 0; i < items.Length; i++)
        {
            made.Fields[i] = type.InstanceFields[i].Slot.Store(items[i]);
        }

        return CilValue.Ref(made);
    }

    private static CilObject Self(CilType type, CilValue[] arguments) =>
        (arguments[0].Kind == CilKind.Address ? arguments[0].AsAddress.Load() : arguments[0]).Reference is CilObject self && self.Type == type
            ? self
            : throw CilFault.InvalidProgram("calls a tuple's method on something that is not that tuple");

    private static CilMethod Method(CilType type, string name, string parameters, CilSlot[] slots, CilSlot? returns, Func<CilExecution, CilValue[], CilValue> native)
    {
        var method = new CilMethod(type, name) { ParameterSlots = slots, Return = returns, Native = native, Key = name + parameters, OpenKey = name + parameters };
        method.Slot = method;
        type.MethodList.Add(method);
        return method;
    }
}
