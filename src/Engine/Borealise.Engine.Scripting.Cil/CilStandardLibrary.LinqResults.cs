// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

using System.Globalization;
using System.Text;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>What walks a sequence at once and gives a result: collections, one element, counts, sums, the smallest and the largest.</summary>
internal static partial class CilStandardLibrary
{
    private static void AddResults(CilHost host)
    {
        host.Method($"{Linq}ToList``1({Source0})", c => CilValue.Ref(ListOf(c, c.MethodArguments[0], Values(c))))
            .Method($"{Linq}ToArray``1({Source0})", c => CilValue.Ref(new CilArray(c.MethodArguments[0], [.. ListOf(c, c.MethodArguments[0], Values(c)).Values])))
            .Method($"{Linq}ToHashSet``1({Source0})", c =>
            {
                var set = new CilSet(CilSlot.HostReference($"{Set}<{c.MethodArguments[0].Name}>", typeof(CilSet), [c.MethodArguments[0]]));
                set.Comparer.Execution = c.Execution;
                using var busy = set.Enter();
                foreach (var value in Values(c))
                {
                    set.Changing(c.Execution, 1);
                    set.Values.Add(Element(set, value));
                }

                return CilValue.Ref(set);
            })
            .Method($"{Linq}ToDictionary``2({Source0},{Func(T0, T1)})", c => MapOf(c, c.MethodArguments[0], null))
            .Method($"{Linq}ToDictionary``3({Source0},{Func(T0, T1)},{Func(T0, T2)})", c => MapOf(c, c.MethodArguments[2], Function(c, 2, "elementSelector")))
            .Method($"{Linq}ToDictionary``2({CilSequences.EnumerableOf($"{Generic}KeyValuePair`2<{T0},{T1}>")})", PairsToMap);
        AddCounting(host);
        AddOne(host, "First", (s, test) => s.First(test));
        AddOne(host, "Last", (s, test) => s.Last(test));
        AddOne(host, "Single", (s, test) => s.Single(test));
        AddOneOr(host, "First", (s, test, none) => s.FirstOrDefault(test, none));
        AddOneOr(host, "Last", (s, test, none) => s.LastOrDefault(test, none));
        AddOneOr(host, "Single", (s, test, none) => s.SingleOrDefault(test, none));
        host.Method($"{Linq}ElementAt``1({Source0},{I})", c => Values(c).ElementAt(c.Int32(1)))
            .Method($"{Linq}ElementAtOrDefault``1({Source0},{I})", c =>
            {
                var at = c.Int32(1);
                foreach (var value in at < 0 ? [] : Values(c).Skip(at))
                {
                    return value;
                }

                return c.MethodArguments[0].Default();
            })
            .Method($"{Linq}Aggregate``1({Source0},{Func(T0, T0, T0)})", c =>
            {
                var (run, f, of) = (new CilRun(c.Execution), Function(c, 1, "func"), c.MethodArguments[0]);
                return Values(c).Aggregate((a, b) => run.Call(f, of, a, b));
            })
            .Method($"{Linq}Aggregate``2({Source0},{T1},{Func(T1, T0, T1)})", c =>
            {
                var (run, f, of) = (new CilRun(c.Execution), Function(c, 2, "func"), c.MethodArguments[1]);
                return Values(c).Aggregate(of.Store(c[1]), (a, b) => run.Call(f, of, a, b));
            });
    }

    private static CilList ListOf(CilCall call, CilSlot element, IEnumerable<CilValue> values)
    {
        var list = new CilList(CilSlot.HostReference($"{List}<{element.Name}>", typeof(CilList), [element]));
        call.Execution.Charge(1);
        foreach (var value in values)
        {
            list.Changing(call.Execution, 1);
            list.Values.Add(element.Store(value));
        }

        return list;
    }

    private static CilMap NewMap(CilCall call, CilSlot key, CilSlot value)
    {
        call.Execution.Charge(1);
        var map = new CilMap(CilSlot.HostReference($"{Map}<{key.Name},{value.Name}>", typeof(CilMap), [key, value]));
        map.Comparer.Execution = call.Execution;
        return map;
    }

    private static CilValue MapOf(CilCall call, CilSlot valueType, CilCallback? value)
    {
        var (run, key, keyType) = (new CilRun(call.Execution), Function(call, 1, "keySelector"), call.MethodArguments[1]);
        var map = NewMap(call, keyType, valueType);
        using var busy = map.Enter();
        foreach (var item in Values(call))
        {
            PutNew(call, map, run.Call(key, keyType, item), value is null ? valueType.Store(item) : run.Call(value, valueType, item));
        }

        return CilValue.Ref(map);
    }

    private static CilValue PairsToMap(CilCall call)
    {
        var map = NewMap(call, call.MethodArguments[0], call.MethodArguments[1]);
        using var busy = map.Enter();
        foreach (var item in Values(call))
        {
            var pair = item.Reference as CilPair ?? throw CilFault.InvalidCast(item.Reference, Generic + "KeyValuePair`2");
            PutNew(call, map, Element(map, pair.Key), Element(map, pair.Value, 1));
        }

        return CilValue.Ref(map);
    }

    private static void PutNew(CilCall call, CilMap map, CilValue key, CilValue value)
    {
        if (key.Kind == CilKind.Reference && key.Reference is null)
        {
            throw NullArgument("key");
        }

        map.Changing(call.Execution, 1);
        if (!map.Values.TryAdd(key, value))
        {
            throw new ArgumentException($"An item with the same key has already been added. Key: {Shown(call, map.Type.TypeArguments[0], key)}");
        }
    }

    private static string? Shown(CilCall call, CilSlot type, CilValue value) => call.Display(type.IsPrimitive ? CilValue.Ref(type.Box(value)) : value);

    private static void AddCounting(CilHost host)
    {
        const string Span = "System.ReadOnlySpan`1<!!0>";
        host.Method($"{Linq}Count``1({Source0})", c => CilValue.I4(Values(c).Count()))
            .Method($"{Linq}LongCount``1({Source0})", c => CilValue.I8(Values(c).LongCount()))
            .Method($"{Linq}Any``1({Source0})", c => CilValue.Bool(Values(c).Any()))
            .Method($"{Linq}Count``1({Source0},{Func(T0, B)})", c => CilValue.I4(Values(c).Count(Test(c))))
            .Method($"{Linq}LongCount``1({Source0},{Func(T0, B)})", c => CilValue.I8(Values(c).LongCount(Test(c))))
            .Method($"{Linq}Any``1({Source0},{Func(T0, B)})", c => CilValue.Bool(Values(c).Any(Test(c))))
            .Method($"{Linq}All``1({Source0},{Func(T0, B)})", c => CilValue.Bool(Values(c).All(Test(c))))
            .Method($"{Linq}Contains``1({Source0},{T0})", Has)
            .Method($"{Linq}SequenceEqual``1({Source0},{Source0})", Equal)
            .Type("System.ReadOnlySpan`1", typeof(object)) // an array the compiler looks through as a span: it is held as the array
            .Method("System.ReadOnlySpan`1::op_Implicit(!0[])", c => CilValue.Ref(CilSlot.Reference(c[0]) ?? new CilArray(c.Type!.TypeArguments[0], [])))
            .Method($"System.MemoryExtensions::Contains``1({Span},{T0})", Has)
            .Method($"System.MemoryExtensions::SequenceEqual``1({Span},{Span})", Equal);

        static CilValue Has(CilCall c)
        {
            var of = c.MethodArguments[0];
            return CilValue.Bool(Values(c).Contains(of.Store(c[1]), Same(of, new CilRun(c.Execution))));
        }

        static CilValue Equal(CilCall c) => CilValue.Bool(Values(c).SequenceEqual(Values(c, 1), Same(c.MethodArguments[0], new CilRun(c.Execution))));
    }

    private static Func<CilValue, bool> Test(CilCall call)
    {
        var (run, test) = (new CilRun(call.Execution), Function(call, 1, "predicate"));
        return v => run.True(test, v);
    }

    private static void AddOne(CilHost host, string name, Func<IEnumerable<CilValue>, Func<CilValue, bool>, CilValue> pick)
    {
        host.Method($"{Linq}{name}``1({Source0},{Func(T0, B)})", c => pick(Values(c), Test(c)))
            .Method($"{Linq}{name}``1({Source0})", c =>
            {
                try
                {
                    return pick(Values(c), _ => true);
                }
                catch (InvalidOperationException nothing) when (nothing.Message.Contains("matching", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(nothing.Message.Contains("no matching", StringComparison.Ordinal) ? "Sequence contains no elements" : "Sequence contains more than one element");
                }
            });
    }

    private static void AddOneOr(CilHost host, string name, Func<IEnumerable<CilValue>, Func<CilValue, bool>, CilValue, CilValue> pick) => host
        .Method($"{Linq}{name}OrDefault``1({Source0})", c => pick(Values(c), _ => true, c.MethodArguments[0].Default()))
        .Method($"{Linq}{name}OrDefault``1({Source0},{T0})", c => pick(Values(c), _ => true, c.MethodArguments[0].Store(c[1])))
        .Method($"{Linq}{name}OrDefault``1({Source0},{Func(T0, B)})", c => pick(Values(c), Test(c), c.MethodArguments[0].Default()))
        .Method($"{Linq}{name}OrDefault``1({Source0},{Func(T0, B)},{T0})", c => pick(Values(c), Test(c), c.MethodArguments[0].Store(c[2])));

    private static void AddNumbers(CilHost host)
    {
        Numbers(host, I, v => (int)CilSlot.Integer(v), CilValue.I4, Enumerable.Sum, s => CilValue.R8(s.Average()), Enumerable.Min, Enumerable.Max);
        Numbers(host, L, CilSlot.Integer, CilValue.I8, Enumerable.Sum, s => CilValue.R8(s.Average()), Enumerable.Min, Enumerable.Max);
        Numbers(host, F, v => (float)CilSlot.Float(v), CilValue.R4, Enumerable.Sum, s => CilValue.R4(s.Average()), Enumerable.Min, Enumerable.Max);
        Numbers(host, D, CilSlot.Float, CilValue.R8, Enumerable.Sum, s => CilValue.R8(s.Average()), Enumerable.Min, Enumerable.Max);
        foreach (var (name, sign) in new[] { ("Min", -1), ("Max", 1) })
        {
            host.Method($"{Linq}{name}``1({Source0})", c => Most(c.MethodArguments[0], Values(c), v => v, sign, skipNull: true))
                .Method($"{Linq}{name}``2({Source0},{Func(T0, T1)})", c => Most(c.MethodArguments[1], Values(c).Select(Selected(c, c.MethodArguments[1])), v => v, sign, skipNull: true))
                .Method($"{Linq}{name}By``2({Source0},{Func(T0, T1)})", c => Most(c.MethodArguments[1], Values(c), Selected(c, c.MethodArguments[1]), sign, skipNull: false, c.MethodArguments[0]));
        }
    }

    private static void Numbers<T>(
        CilHost host, string type, Func<CilValue, T> read, Func<T, CilValue> write,
        Func<IEnumerable<T>, T> sum, Func<IEnumerable<T>, CilValue> average, Func<IEnumerable<T>, T> min, Func<IEnumerable<T>, T> max)
    {
        foreach (var (name, result) in new (string, Func<IEnumerable<T>, CilValue>)[] { ("Sum", s => write(sum(s))), ("Average", average), ("Min", s => write(min(s))), ("Max", s => write(max(s))) })
        {
            host.Method($"{Linq}{name}({CilSequences.EnumerableOf(type)})", c => result(Values(c).Select(read)))
                .Method($"{Linq}{name}``1({Source0},{Func(T0, type)})", c =>
                {
                    var (run, f) = (new CilRun(c.Execution), Function(c, 1));
                    return result(Values(c).Select(v => read(run.Execution.Invoke(f, [v]))));
                });
        }
    }

    private static Func<CilValue, CilValue> Selected(CilCall call, CilSlot to)
    {
        var (run, f) = (new CilRun(call.Execution), Function(call, 1));
        return v => run.Call(f, to, v);
    }

    /// <summary>The first of the largest (or smallest, <paramref name="sign"/> -1) by a key.</summary>
    private static CilValue Most(CilSlot keyType, IEnumerable<CilValue> values, Func<CilValue, CilValue> key, int sign, bool skipNull, CilSlot? of = null)
    {
        (CilValue Value, CilValue Key)? best = null;
        foreach (var value in values)
        {
            var by = key(value);
            if (by.Kind == CilKind.Reference && by.Reference is null)
            {
                best ??= skipNull ? null : (value, by);
                continue;
            }

            if (best is not { } before || (before.Key.Kind == CilKind.Reference && before.Key.Reference is null) || CilSequences.Compare(keyType, by, before.Key) * sign > 0)
            {
                best = (value, by);
            }
        }

        var type = of ?? keyType;
        return best?.Value ?? (type.Kind == CilSlotKind.Object ? CilValue.Null : throw new InvalidOperationException("Sequence contains no elements"));
    }

    /// <summary>What anonymous types and tuples compare their fields with, and how an anonymous type prints itself.</summary>
    private static void AddComparers(CilHost host)
    {
        const string Equality = Generic + "EqualityComparer`1", Order = Generic + "Comparer`1";
        host.Type(Equality, typeof(CilDefaultComparer)).Type(Order, typeof(CilDefaultComparer))
            .Method($"{Equality}::get_Default()", c => CilValue.Ref(new CilDefaultComparer(c.Type!)))
            .Method($"{Order}::get_Default()", c => CilValue.Ref(new CilDefaultComparer(c.Type!)))
            .Method($"{Equality}::Equals(!0,!0)", c => CilValue.Bool(Comparer(c).Equals(c[1], c[2])))
            .Method($"{Equality}::GetHashCode(!0)", c => CilValue.I4(Comparer(c) is var comparer && c[1] is { Kind: CilKind.Reference, Reference: { } value } ? c.HashCode(value) : comparer.GetHashCode(c[1])))
            .Method($"{Order}::Compare(!0,!0)", c => CilValue.I4(CilSequences.Compare(Comparer(c).Type, c[1], c[2])))
            .Method($"{S}::Format({S},{O}[])", c => c.Return(Formatted(c, c.String(0), Items(c, 1))))
            .Method($"{S}::Format({S},{O})", c => c.Return(Formatted(c, c.String(0), [c[1]])))
            .Method($"{S}::Format({S},{O},{O})", c => c.Return(Formatted(c, c.String(0), [c[1], c[2]])))
            .Method($"{S}::Format({S},{O},{O},{O})", c => c.Return(Formatted(c, c.String(0), [c[1], c[2], c[3]])))
            .Method($"{S}::Format(System.IFormatProvider,{S},{O}[])", c => c.Return(Formatted(c, c.String(1), Items(c, 2))))
            .Method($"{S}::Format(System.IFormatProvider,{S},{O})", c => c.Return(Formatted(c, c.String(1), [c[2]])))
            .Method($"{S}::Format(System.IFormatProvider,{S},{O},{O})", c => c.Return(Formatted(c, c.String(1), [c[2], c[3]])))
            .Method($"{S}::Format(System.IFormatProvider,{S},{O},{O},{O})", c => c.Return(Formatted(c, c.String(1), [c[2], c[3], c[4]])));
    }

    private static CilValueComparer Comparer(CilCall call) =>
        new((call.Object(0) as CilDefaultComparer ?? throw CilFault.InvalidCast(call.Object(0), "a comparer")).Type.TypeArguments[0]) { Execution = call.Execution };

    private sealed class CilDefaultComparer(CilSlot type) : ICilTyped
    {
        public string TypeName => type.Name;

        public CilSlot Type => type;
    }

    /// <summary>string.Format, piece by piece within the longest string allowed: the runtime's own pads to a million characters before anybody counts.</summary>
    private static string Formatted(CilCall call, string? format, CilValue[] values)
    {
        format = format ?? throw NullArgument("format");
        var text = new StringBuilder();
        for (var i = 0; i < format.Length; i++)
        {
            var c = format[i];
            if (c is '{' or '}' && i + 1 < format.Length && format[i + 1] == c)
            {
                text.Append(c);
                i++;
                continue;
            }

            if (c is not ('{' or '}'))
            {
                text.Append(c);
                continue;
            }

            var end = c == '{' ? format.IndexOf('}', i) : -1;
            var parts = end < 0 ? [] : format[(i + 1)..end].Split(':', 2);
            var place = end < 0 ? [] : parts[0].Split(',', 2);
            var width = 0;
            if (end < 0 || !int.TryParse(place[0], NumberStyles.None, Invariant, out var index) || index >= values.Length
                || (place.Length == 2 && !int.TryParse(place[1], NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite, Invariant, out width)))
            {
                throw new FormatException("Input string was not in a correct format.");
            }

            CheckFormat(parts.Length == 2 ? parts[1] : null);
            if (width is < -CilLimits.MaxStringLengthCap or > CilLimits.MaxStringLengthCap || text.Length + Math.Abs(width) > call.Execution.MaxStringLength)
            {
                throw CilFault.Budget($"A string longer than {call.Execution.MaxStringLength} characters.");
            }

            var shown = values[index].Reference is IFormattable number ? number.ToString(parts.Length == 2 ? parts[1] : null, Invariant) : call.Display(values[index]) ?? "";
            text.Append(width < 0 ? shown.PadRight(-width) : shown.PadLeft(width));
            i = end;
        }

        return text.ToString();
    }
}
