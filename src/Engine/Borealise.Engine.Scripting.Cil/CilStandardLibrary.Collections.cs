// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// List, Dictionary, HashSet, Queue and Stack, with their enumerators (foreach) and Dictionary's key and value views.
/// Every added value counts against the budget, and no collection holds more than the longest array allowed.
/// </summary>
internal static partial class CilStandardLibrary
{
    private const string Generic = "System.Collections.Generic.";

    private static void AddCollections(CilHost host)
    {
        host.Type(Generic + "List`1", typeof(CilList)).Type(Generic + "Dictionary`2", typeof(CilMap))
            .Type(Generic + "HashSet`1", typeof(CilSet)).Type(Generic + "Queue`1", typeof(CilLine)).Type(Generic + "Stack`1", typeof(CilLine))
            .Type(Generic + "KeyValuePair`2", typeof(CilPair))
            .Type(Generic + "Dictionary`2+KeyCollection", typeof(CilMapView)).Type(Generic + "Dictionary`2+ValueCollection", typeof(CilMapView))
            .Method(Generic + "KeyValuePair`2::get_Key()", c => Pair(c).Key)
            .Method(Generic + "KeyValuePair`2::get_Value()", c => Pair(c).Value)
            .Method(Generic + "KeyValuePair`2::Deconstruct(!0&,!1&)", c => { c.Store(1, Pair(c).Key); c.Store(2, Pair(c).Value); return default; });
        foreach (var enumerable in new[] { "List`1", "Dictionary`2", "HashSet`1", "Queue`1", "Stack`1", "Dictionary`2+KeyCollection", "Dictionary`2+ValueCollection" })
        {
            var enumerator = $"{Generic}{enumerable}+Enumerator";
            host.Type(enumerator, typeof(CilEnumerator))
                .Method($"{Generic}{enumerable}::GetEnumerator()", c => Enumerate(c))
                .Method($"{enumerator}::MoveNext()", c => CilValue.Bool(Enumerator(c).MoveNext()))
                .Method($"{enumerator}::get_Current()", c => Enumerator(c).Current)
                .Method($"{enumerator}::Dispose()", _ => default);
        }

        AddList(host);
        AddDictionary(host);
        AddLines(host);
    }

    private static CilValue Enumerate(CilCall call) => CilValue.Ref(call.Object(0) switch
    {
        CilMapView view => new CilEnumerator(view.Map, view.Keys ? view.Map.Values.Keys : view.Map.Values.Values),
        CilCollection collection => new CilEnumerator(collection, collection.Items()),
        var other => throw CilFault.InvalidCast(other, "a collection"),
    });

    private static CilEnumerator Enumerator(CilCall call) => call.Object(0) as CilEnumerator ?? throw CilFault.InvalidCast(call.Object(0), "an enumerator");

    private static CilPair Pair(CilCall call) => call.Object(0) as CilPair ?? throw CilFault.InvalidCast(call.Object(0), Generic + "KeyValuePair`2");

    private static T Collection<T>(CilCall call)
        where T : CilCollection => call.Object(0) as T ?? throw CilFault.InvalidCast(call.Object(0), call.Host?.DeclaringType ?? typeof(T).Name);

    /// <summary>A value as the collection's element (or key) type stores it: truncated, copied.</summary>
    private static CilValue Element(CilCollection collection, CilValue value, int argument = 0) => collection.Type.TypeArguments[argument].Store(value);

    /// <summary>The runtime's exception for a null argument, named as the runtime names it.</summary>
    private static ArgumentNullException NullArgument(string parameter) => new(parameter);

    private static CilValue New(CilCall call, CilCollection created)
    {
        if (call.Arguments.Length > 0 && call.Int32(0) < 0)
        {
            throw new ArgumentOutOfRangeException(NullArgument("capacity").ParamName, "Non-negative number required.");
        }

        call.Execution.Charge(1); // a capacity is only a hint: the collection grows as values are added, each counted
        return CilValue.Ref(created);
    }

    private static void AddLines(CilHost host)
    {
        foreach (var (name, isStack, put, take) in new[] { ("Queue`1", false, "Enqueue", "Dequeue"), ("Stack`1", true, "Push", "Pop") })
        {
            var type = Generic + name;
            var empty = isStack ? "Stack empty." : "Queue empty.";
            host.Method($"{type}::.ctor()", c => New(c, new CilLine(c.Type!, isStack)))
                .Method($"{type}::.ctor(System.Int32)", c => New(c, new CilLine(c.Type!, isStack)))
                .Method($"{type}::get_Count()", c => CilValue.I4(Collection<CilLine>(c).Count))
                .Method($"{type}::{put}(!0)", c =>
                {
                    var line = Collection<CilLine>(c);
                    line.Changing(c.Execution, 1);
                    line.Values.AddLast(Element(line, c[1]));
                    return default;
                })
                .Method($"{type}::{take}()", c => Take(Collection<CilLine>(c), c.Execution, remove: true) ?? throw new InvalidOperationException(empty))
                .Method($"{type}::Peek()", c => Take(Collection<CilLine>(c), c.Execution, remove: false) ?? throw new InvalidOperationException(empty))
                .Method($"{type}::Try{take}(!0&)", c => TryTake(c, remove: true))
                .Method($"{type}::TryPeek(!0&)", c => TryTake(c, remove: false))
                .Method($"{type}::Contains(!0)", c => CilValue.Bool(Contains(c, Collection<CilLine>(c).Values, c[1])))
                .Method($"{type}::Clear()", c => { var line = Collection<CilLine>(c); line.Changing(c.Execution, 0); line.Values.Clear(); return default; });
        }
    }

    private static CilValue? Take(CilLine line, CilExecution execution, bool remove)
    {
        var node = line.IsStack ? line.Values.Last : line.Values.First;
        if (node is null)
        {
            return null;
        }

        if (remove)
        {
            line.Changing(execution, 0);
            line.Values.Remove(node);
        }

        return node.Value;
    }

    private static CilValue TryTake(CilCall call, bool remove)
    {
        var line = Collection<CilLine>(call);
        var value = Take(line, call.Execution, remove);
        call.Store(1, value ?? line.Type.TypeArguments[0].Default());
        return CilValue.Bool(value is not null);
    }

    /// <summary>Whether the values hold one equal to <paramref name="value"/>, by the element type's default equality.</summary>
    private static bool Contains(CilCall call, IEnumerable<CilValue> values, CilValue value)
    {
        var collection = Collection<CilCollection>(call);
        var comparer = new CilValueComparer(collection.Type.TypeArguments[0]) { Execution = call.Execution };
        var stored = Element(collection, value);
        return values.Any(v => comparer.Equals(v, stored));
    }
}
