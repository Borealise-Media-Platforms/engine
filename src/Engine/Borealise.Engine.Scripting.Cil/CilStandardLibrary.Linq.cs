// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// LINQ over anything a foreach goes through. The lazy operators give a <see cref="CilSequence"/> that runs the base library's own operator over
/// guest values when it is walked, so order, laziness and stopping early are the runtime's; the rest is in CilStandardLibrary.LinqResults.cs.
/// </summary>
internal static partial class CilStandardLibrary
{
    private const string Linq = "System.Linq.Enumerable::";
    private const string T0 = "!!0", T1 = "!!1", T2 = "!!2";
    private const string B = "System.Boolean";

    private static readonly string Source0 = CilSequences.EnumerableOf(T0);

    private static string Func(params string[] types) => $"System.Func`{types.Length}<{string.Join(",", types)}>";

    private static void AddLinq(CilHost host)
    {
        host.Type("System.Linq.IOrderedEnumerable`1", typeof(CilOrdered)).Type("System.Linq.IGrouping`2", typeof(CilGrouping))
            .Method("System.Linq.IGrouping`2::get_Key()", c => (c.Object(0) as CilGrouping ?? throw CilFault.InvalidCast(c.Object(0), "System.Linq.IGrouping`2")).Key);
        AddMakers(host);
        AddPicking(host);
        AddProjections(host);
        AddSets(host);
        AddOrdering(host);
        AddGrouping(host);
        AddResults(host);
        AddNumbers(host);
    }

    /// <summary>An operator over one source that gives values of the type argument <paramref name="result"/>.</summary>
    private static void Lazy(CilHost host, string signature, int result, Func<CilCall, Func<CilRun, IEnumerable<CilValue>, IEnumerable<CilValue>>> make) =>
        host.Method(Linq + signature, c =>
        {
            var source = SourceOf(c, 0);
            var body = make(c);
            return Sequence(c, c.MethodArguments[result], run => body(run, CilSequences.Open(run, source)));
        });

    private static CilValue Sequence(CilCall call, CilSlot element, Func<CilRun, IEnumerable<CilValue>> open)
    {
        call.Execution.Charge(1);
        return CilValue.Ref(new CilSequence(element, open));
    }

    private static object SourceOf(CilCall call, int index, string name = "source") => CilSlot.Reference(call[index]) ?? throw NullArgument(name);

    private static CilCallback Function(CilCall call, int index, string name = "selector") => Callback(call, index) ?? throw NullArgument(name);

    private static IEnumerable<CilValue> Values(CilCall call, int index = 0) => CilSequences.Open(new CilRun(call.Execution), SourceOf(call, index));

    private static CilValueComparer Same(CilSlot type, CilRun run) => new(type) { Run = run };

    private static void AddMakers(CilHost host) => host
        .Method($"{Linq}Range({I},{I})", c =>
        {
            var (start, count) = (c.Int32(0), c.Int32(1));
            return count >= 0 && (long)start + count - 1 <= int.MaxValue
                ? Sequence(c, CilSlot.Int32, _ => Enumerable.Range(start, count).Select(CilValue.I4))
                : throw new ArgumentOutOfRangeException(NullArgument("count").ParamName);
        })
        .Method($"{Linq}Repeat``1({T0},{I})", c =>
        {
            var (value, count) = (c.MethodArguments[0].Store(c[0]), c.Int32(1));
            return count >= 0 ? Sequence(c, c.MethodArguments[0], _ => Enumerable.Repeat(value, count)) : throw new ArgumentOutOfRangeException(NullArgument("count").ParamName);
        })
        .Method($"{Linq}Empty``1()", c => Sequence(c, c.MethodArguments[0], _ => []))
        .Method($"{Linq}AsEnumerable``1({Source0})", c => c[0]);

    private static void AddPicking(CilHost host)
    {
        foreach (var (name, apply) in new (string, Func<IEnumerable<CilValue>, Func<CilValue, bool>, IEnumerable<CilValue>>)[]
                 { ("Where", Enumerable.Where), ("TakeWhile", Enumerable.TakeWhile), ("SkipWhile", Enumerable.SkipWhile) })
        {
            Lazy(host, $"{name}``1({Source0},{Func(T0, B)})", 0, c => { var test = Function(c, 1, "predicate"); return (run, s) => apply(s, v => run.True(test, v)); });
        }

        foreach (var (name, apply) in new (string, Func<IEnumerable<CilValue>, Func<CilValue, int, bool>, IEnumerable<CilValue>>)[]
                 { ("Where", Enumerable.Where), ("TakeWhile", Enumerable.TakeWhile), ("SkipWhile", Enumerable.SkipWhile) })
        {
            Lazy(host, $"{name}``1({Source0},{Func(T0, I, B)})", 0, c => { var test = Function(c, 1, "predicate"); return (run, s) => apply(s, (v, i) => run.True(test, v, CilValue.I4(i))); });
        }

        foreach (var (name, apply) in new (string, Func<IEnumerable<CilValue>, int, IEnumerable<CilValue>>)[]
                 { ("Take", Enumerable.Take), ("Skip", Enumerable.Skip), ("TakeLast", Enumerable.TakeLast), ("SkipLast", Enumerable.SkipLast) })
        {
            Lazy(host, $"{name}``1({Source0},{I})", 0, c => { var count = c.Int32(1); return (_, s) => apply(s, count); });
        }

        Lazy(host, $"Append``1({Source0},{T0})", 0, c => { var value = c.MethodArguments[0].Store(c[1]); return (_, s) => s.Append(value); });
        Lazy(host, $"Prepend``1({Source0},{T0})", 0, c => { var value = c.MethodArguments[0].Store(c[1]); return (_, s) => s.Prepend(value); });
        Lazy(host, $"Reverse``1({Source0})", 0, _ => (_, s) => s.Reverse());
        Lazy(host, $"Reverse``1({T0}[])", 0, _ => (_, s) => s.Reverse());
        Lazy(host, $"DefaultIfEmpty``1({Source0})", 0, c => { var none = c.MethodArguments[0].Default(); return (_, s) => s.DefaultIfEmpty(none); });
        Lazy(host, $"DefaultIfEmpty``1({Source0},{T0})", 0, c => { var none = c.MethodArguments[0].Store(c[1]); return (_, s) => s.DefaultIfEmpty(none); });
        Lazy(host, $"Concat``1({Source0},{Source0})", 0, c => { var second = SourceOf(c, 1, "second"); return (run, s) => s.Concat(CilSequences.Open(run, second)); });
    }

    private static void AddProjections(CilHost host)
    {
        Lazy(host, $"Select``2({Source0},{Func(T0, T1)})", 1, c => { var (f, to) = (Function(c, 1), c.MethodArguments[1]); return (run, s) => s.Select(v => run.Call(f, to, v)); });
        Lazy(host, $"Select``2({Source0},{Func(T0, I, T1)})", 1, c => { var (f, to) = (Function(c, 1), c.MethodArguments[1]); return (run, s) => s.Select((v, i) => run.Call(f, to, v, CilValue.I4(i))); });
        Lazy(host, $"SelectMany``2({Source0},{Func(T0, CilSequences.EnumerableOf(T1))})", 1, c =>
        {
            var f = Function(c, 1);
            return (run, s) => s.SelectMany(v => Inner(run, f, v));
        });
        Lazy(host, $"SelectMany``3({Source0},{Func(T0, CilSequences.EnumerableOf(T1))},{Func(T0, T1, T2)})", 2, c =>
        {
            var (f, both, to) = (Function(c, 1), Function(c, 2, "resultSelector"), c.MethodArguments[2]);
            return (run, s) => s.SelectMany(v => Inner(run, f, v), (v, inner) => run.Call(both, to, v, inner));
        });
        Lazy(host, $"Zip``3({Source0},{CilSequences.EnumerableOf(T1)},{Func(T0, T1, T2)})", 2, c =>
        {
            var (second, both, to) = (SourceOf(c, 1, "second"), Function(c, 2, "resultSelector"), c.MethodArguments[2]);
            return (run, s) => s.Zip(CilSequences.Open(run, second), (a, b) => run.Call(both, to, a, b));
        });
        host.Method($"{Linq}Zip``2({Source0},{CilSequences.EnumerableOf(T1)})", c =>
        {
            var (first, second, tuple) = (SourceOf(c, 0, "first"), SourceOf(c, 1, "second"), Tuple(c));
            return Sequence(c, CilSlot.GuestType(tuple), run => CilSequences.Open(run, first).Zip(CilSequences.Open(run, second), (a, b) => CilTuples.Of(tuple, a, b)));
        });
        host.Method($"{Linq}Index``1({Source0})", c =>
        {
            var (source, tuple) = (SourceOf(c, 0), Tuple(c));
            return Sequence(c, CilSlot.GuestType(tuple), run => CilSequences.Open(run, source).Select((v, i) => CilTuples.Of(tuple, CilValue.I4(i), v)));
        });
        host.Method($"{Linq}Chunk``1({Source0},{I})", c =>
        {
            var (source, size, element) = (SourceOf(c, 0), c.Int32(1), c.MethodArguments[0]);
            return size > 0
                ? Sequence(c, CilSlot.ArrayOf(element), run => CilSequences.Open(run, source).Chunk(size).Select(part => { run.Execution.Charge(part.Length + 1); return CilValue.Ref(new CilArray(element, part)); }))
                : throw new ArgumentOutOfRangeException(NullArgument("size").ParamName);
        });
        const string Untyped = "System.Collections.IEnumerable";
        host.Method($"{Linq}OfType``1({Untyped})", c =>
        {
            var (source, to) = (SourceOf(c, 0), c.MethodArguments[0]);
            return Sequence(c, to, run => Boxed(run, source).Where(v => IsA(to, v.Reference)).Select(v => Unboxed(to, v)));
        });
        host.Method($"{Linq}Cast``1({Untyped})", c =>
        {
            var (source, to) = (SourceOf(c, 0), c.MethodArguments[0]);
            return Sequence(c, to, run => Boxed(run, source).Select(v => v.Reference is null || IsA(to, v.Reference) ? Unboxed(to, v) : throw CilFault.InvalidCast(v.Reference, to.Name)));
        });
    }

    private static CilType Tuple(CilCall call) => call.Host?.Tuple ?? throw CilFault.InvalidProgram("calls a method of tuples without their type");

    private static IEnumerable<CilValue> Inner(CilRun run, CilCallback function, CilValue value) =>
        CilSequences.Open(run, CilSlot.Reference(run.Execution.Invoke(function, [value])) ?? throw CilFault.NullReference());

    /// <summary>The values as objects, for casts.</summary>
    private static IEnumerable<CilValue> Boxed(CilRun run, object source)
    {
        var element = CilSequences.ElementOf(source);
        return CilSequences.Open(run, source).Select(v => v.Kind == CilKind.Reference || element is null ? v : CilValue.Ref(element.Box(v)));
    }

    private static bool IsA(CilSlot type, object? value) => type.IsPrimitive ? value is not null && value.GetType() == type.Host : type.IsInstance(value);

    private static CilValue Unboxed(CilSlot type, CilValue value) => type.IsPrimitive ? type.Unbox(value.Reference) : type.Store(value);

    private static void AddSets(CilHost host)
    {
        Lazy(host, $"Distinct``1({Source0})", 0, c => { var of = c.MethodArguments[0]; return (run, s) => s.Distinct(Same(of, run)); });
        Lazy(host, $"DistinctBy``2({Source0},{Func(T0, T1)})", 0, c =>
        {
            var (f, key) = (Function(c, 1, "keySelector"), c.MethodArguments[1]);
            return (run, s) => s.DistinctBy(v => run.Call(f, key, v), Same(key, run));
        });
        foreach (var (name, apply) in new (string, Func<IEnumerable<CilValue>, IEnumerable<CilValue>, IEqualityComparer<CilValue>, IEnumerable<CilValue>>)[]
                 { ("Union", Enumerable.Union), ("Intersect", Enumerable.Intersect), ("Except", Enumerable.Except) })
        {
            Lazy(host, $"{name}``1({Source0},{Source0})", 0, c =>
            {
                var (second, of) = (SourceOf(c, 1, "second"), c.MethodArguments[0]);
                return (run, s) => apply(s, CilSequences.Open(run, second), Same(of, run));
            });
        }
    }

    private static void AddOrdering(CilHost host)
    {
        const string Ordered = "System.Linq.IOrderedEnumerable`1<!!0>";
        foreach (var (suffix, descending) in new[] { ("", false), ("Descending", true) })
        {
            host.Method($"{Linq}OrderBy{suffix}``2({Source0},{Func(T0, T1)})", c =>
                    By(c, new CilOrdered(c.MethodArguments[0], SourceOf(c, 0), [new CilOrdered.By(Function(c, 1, "keySelector"), c.MethodArguments[1], descending)])))
                .Method($"{Linq}Order{suffix}``1({Source0})", c =>
                    By(c, new CilOrdered(c.MethodArguments[0], SourceOf(c, 0), [new CilOrdered.By(null, c.MethodArguments[0], descending)])))
                .Method($"{Linq}ThenBy{suffix}``2({Ordered},{Func(T0, T1)})", c =>
                    By(c, (SourceOf(c, 0) as CilOrdered ?? throw CilFault.InvalidCast(c.Object(0), Ordered)).Then(new CilOrdered.By(Function(c, 1, "keySelector"), c.MethodArguments[1], descending))));
        }

        static CilValue By(CilCall call, CilOrdered made)
        {
            call.Execution.Charge(1);
            return CilValue.Ref(made);
        }
    }

    private static void AddGrouping(CilHost host)
    {
        var many = CilSequences.EnumerableOf(T0);
        host.Method($"{Linq}GroupBy``2({Source0},{Func(T0, T1)})", c =>
            {
                var (source, key, of, element) = (SourceOf(c, 0), Function(c, 1, "keySelector"), c.MethodArguments[1], c.MethodArguments[0]);
                return Sequence(c, GroupSlot(of, element), run => Groups(run, source, key, of, null, element).Select(g => CilValue.Ref(g)));
            })
            .Method($"{Linq}GroupBy``3({Source0},{Func(T0, T1)},{Func(T0, T2)})", c =>
            {
                var (source, key, value, of, element) = (SourceOf(c, 0), Function(c, 1, "keySelector"), Function(c, 2, "elementSelector"), c.MethodArguments[1], c.MethodArguments[2]);
                return Sequence(c, GroupSlot(of, element), run => Groups(run, source, key, of, value, element).Select(g => CilValue.Ref(g)));
            })
            .Method($"{Linq}GroupBy``3({Source0},{Func(T0, T1)},{Func(T1, many, T2)})", c =>
            {
                var (source, key, result, of, element, to) = (SourceOf(c, 0), Function(c, 1, "keySelector"), Function(c, 2, "resultSelector"), c.MethodArguments[1], c.MethodArguments[0], c.MethodArguments[2]);
                return Sequence(c, to, run => Groups(run, source, key, of, null, element).Select(g => run.Call(result, to, g.Key, CilValue.Ref(g))));
            })
            .Method($"{Linq}Join``4({Source0},{CilSequences.EnumerableOf(T1)},{Func(T0, T2)},{Func(T1, T2)},{Func(T0, T1, "!!3")})", c =>
            {
                var (outer, inner, outerKey, innerKey, both) = (SourceOf(c, 0, "outer"), SourceOf(c, 1, "inner"), Function(c, 2, "outerKeySelector"), Function(c, 3, "innerKeySelector"), Function(c, 4, "resultSelector"));
                var (key, to) = (c.MethodArguments[2], c.MethodArguments[3]);
                return Sequence(c, to, run => CilSequences.Open(run, outer).Join(
                    CilSequences.Open(run, inner), a => run.Call(outerKey, key, a), b => run.Call(innerKey, key, b), (a, b) => run.Call(both, to, a, b), Same(key, run)));
            });
    }

    private static CilSlot GroupSlot(CilSlot key, CilSlot element) => CilSlot.HostReference(CilGrouping.NameOf(key, element), typeof(CilGrouping), [key, element]);

    private static IEnumerable<CilGrouping> Groups(CilRun run, object source, CilCallback key, CilSlot keyType, CilCallback? value, CilSlot element)
    {
        var groups = new List<CilGrouping>();
        var byKey = new Dictionary<CilValue, CilGrouping>(Same(keyType, run));
        foreach (var item in CilSequences.Open(run, source))
        {
            var of = run.Call(key, keyType, item);
            if (!byKey.TryGetValue(of, out var group))
            {
                run.Execution.Charge(1);
                byKey[of] = group = new CilGrouping(of, keyType, element, []);
                groups.Add(group);
            }

            run.Execution.Charge(1);
            group.Values.Add(value is null ? item : run.Call(value, element, item));
        }

        foreach (var group in groups)
        {
            yield return group;
        }
    }
}
