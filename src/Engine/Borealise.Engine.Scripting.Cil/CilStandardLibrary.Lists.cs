// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

using System.Runtime.ExceptionServices;

namespace Borealise.Engine.Scripting.Cil;

internal static partial class CilStandardLibrary
{
    private const string List = Generic + "List`1";

    private static void AddList(CilHost host)
    {
        host.Method($"{List}::.ctor()", c => New(c, new CilList(c.Type!)))
            .Method($"{List}::.ctor(System.Int32)", c => New(c, new CilList(c.Type!)))
            .Method($"{List}::get_Count()", c => CilValue.I4(Collection<CilList>(c).Count))
            .Method($"{List}::get_Item(System.Int32)", c => Collection<CilList>(c).Values[c.Int32(1)])
            .Method($"{List}::set_Item(System.Int32,!0)", c =>
            {
                var list = Changed(c, 0);
                list.Values[c.Int32(1)] = Element(list, c[2]);
                return default;
            })
            .Method($"{List}::Add(!0)", c =>
            {
                var list = Changed(c, 1);
                list.Values.Add(Element(list, c[1]));
                return default;
            })
            .Method($"{List}::Insert(System.Int32,!0)", c =>
            {
                var list = Changed(c, 1);
                list.Values.Insert(c.Int32(1), Element(list, c[2]));
                return default;
            })
            .Method($"{List}::RemoveAt(System.Int32)", c => { Changed(c, 0).Values.RemoveAt(c.Int32(1)); return default; })
            .Method($"{List}::Clear()", c => { Changed(c, 0).Values.Clear(); return default; })
            .Method($"{List}::Reverse()", c => { Changed(c, 0).Values.Reverse(); return default; })
            .Method($"{List}::Contains(!0)", c => CilValue.Bool(IndexOf(c, c[1]) >= 0))
            .Method($"{List}::IndexOf(!0)", c => CilValue.I4(IndexOf(c, c[1])))
            .Method($"{List}::Remove(!0)", c =>
            {
                var index = IndexOf(c, c[1]);
                if (index >= 0)
                {
                    Changed(c, 0).Values.RemoveAt(index);
                }

                return CilValue.Bool(index >= 0);
            })
            .Method($"{List}::ToArray()", c =>
            {
                var list = Collection<CilList>(c);
                c.Execution.Charge(list.Count + 1);
                return CilValue.Ref(new CilArray(list.Type.TypeArguments[0], [.. list.Values.Select(v => list.Type.TypeArguments[0].Store(v))]));
            })
            .Method($"{List}::Sort()", c => Sort(c, null))
            .Method($"{List}::Sort(System.Comparison`1<!0>)", c => Sort(c, c.Object(1) as CilCallback ?? throw CilFault.InvalidCast(c.Object(1), "System.Comparison`1")))
            .Method($"{List}::Find(System.Predicate`1<!0>)", c => FindIndex(c) is var i and >= 0 ? Collection<CilList>(c).Values[i] : Collection<CilList>(c).Type.TypeArguments[0].Default())
            .Method($"{List}::FindIndex(System.Predicate`1<!0>)", c => CilValue.I4(FindIndex(c)))
            .Method($"{List}::Exists(System.Predicate`1<!0>)", c => CilValue.Bool(FindIndex(c) >= 0))
            .Method($"{List}::RemoveAll(System.Predicate`1<!0>)", c =>
            {
                var list = Collection<CilList>(c);
                var match = Callback(c, 1) ?? throw NullArgument("match");
                var execution = c.Execution;
                var kept = list.Values.Where(v => execution.Invoke(match, [v]) is not { Kind: CilKind.Int32, AsInt32: not 0 }).ToList();
                var removed = list.Count - kept.Count;
                Changed(c, 0);
                list.Values.Clear();
                list.Values.AddRange(kept);
                return CilValue.I4(removed);
            })
            .Method($"{List}::ForEach(System.Action`1<!0>)", c =>
            {
                var list = Collection<CilList>(c);
                var action = Callback(c, 1) ?? throw NullArgument("action");
                foreach (var value in list.Values)
                {
                    c.Execution.Invoke(action, [value]); // a change to the list stops the loop, as in the runtime
                }

                return default;
            });
    }

    private static CilList Changed(CilCall call, int added)
    {
        var list = Collection<CilList>(call);
        list.Changing(call.Execution, added);
        return list;
    }

    private static int IndexOf(CilCall call, CilValue value)
    {
        var list = Collection<CilList>(call);
        var comparer = new CilValueComparer(list.Type.TypeArguments[0]) { Execution = call.Execution };
        var stored = Element(list, value);
        var version = list.Version;
        for (var i = 0; i < list.Count; i++)
        {
            if (comparer.Equals(list.Values[i], stored))
            {
                return i;
            }

            if (list.Version != version)
            {
                throw new InvalidOperationException("Collection was modified; enumeration operation may not execute.");
            }
        }

        return -1;
    }

    private static int FindIndex(CilCall call)
    {
        var list = Collection<CilList>(call);
        var match = Callback(call, 1) ?? throw NullArgument("match");
        for (var i = 0; i < list.Count; i++)
        {
            if (call.Execution.Invoke(match, [list.Values[i]]) is { Kind: CilKind.Int32, AsInt32: not 0 })
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The runtime's sort (the same order for equal elements); primitives and strings sort without a comparison.</summary>
    private static CilValue Sort(CilCall call, CilCallback? comparison)
    {
        var list = Collection<CilList>(call);
        var element = list.Type.TypeArguments[0];
        if (comparison is null && !element.IsPrimitive && element != CilSlot.String)
        {
            throw new InvalidOperationException("Failed to compare two elements in the array.");
        }

        var execution = call.Execution;
        Comparison<CilValue> compare = comparison is null
            ? (a, b) => element.IsPrimitive ? Compare(element.Box(a), element.Box(b)) : string.CompareOrdinal(a.Reference as string, b.Reference as string)
            : (a, b) => execution.Invoke(comparison, [a, b]).AsInt32;
        try
        {
            using var busy = list.Enter();
            list.Changing(execution, 0);
            list.Values.Sort(compare);
        }
        catch (InvalidOperationException wrapped) when (wrapped.InnerException is CilRuntimeException or CilGuestException)
        {
            ExceptionDispatchInfo.Throw(wrapped.InnerException); // the sort wraps what the comparison threw: a budget must stay a budget
        }

        return default;
    }
}
