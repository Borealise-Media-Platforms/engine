// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

using System.Runtime.ExceptionServices;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>Everything a foreach goes through, one way: arrays, collections, dictionary views, strings, lazy sequences and guest iterators.</summary>
internal static class CilSequences
{
    private const string Enumerable = "System.Collections.Generic.IEnumerable`1";
    private const string Enumerator = "System.Collections.Generic.IEnumerator`1";

    public static string EnumerableOf(string element) => $"{Enumerable}<{element}>";

    /// <summary>The element type of a host sequence; null: not one.</summary>
    public static CilSlot? ElementOf(object? source) => source switch
    {
        CilArray array => array.Element,
        CilMap map => map.Pair,
        CilCollection collection => collection.Type.TypeArguments[0],
        CilMapView view => view.Map.Type.TypeArguments[view.Keys ? 0 : 1],
        CilSequence sequence => sequence.Element,
        string => CilSlot.Char,
        _ => null,
    };

    /// <summary>Whether a host object is an instance of a built-in interface: of IEnumerable, or of IEnumerable&lt;T&gt; of its elements.</summary>
    public static bool Implements(object source, CilType type) => ElementOf(source) is { } element
        && (type.FullName == "System.Collections.IEnumerable" || type.FullName == EnumerableOf(element.Name) || (!element.IsPrimitive && element.Kind == CilSlotKind.Object && type.FullName == EnumerableOf("System.Object")));

    /// <summary>The values, one at a time; a value costs an instruction.</summary>
    public static IEnumerable<CilValue> Open(CilRun run, object source) => source switch
    {
        CilSequence sequence => sequence.Items(run),
        CilArray array => Counted(run, array.Items),
        CilCollection collection => Walked(run, new CilEnumerator(collection, collection.Items())),
        CilMapView view => Walked(run, new CilEnumerator(view)),
        string text => Counted(run, text.Select(c => CilValue.I4(c))),
        CilObject guest => Guest(run, guest),
        _ => throw CilFault.InvalidCast(source, Enumerable),
    };

    private static IEnumerable<CilValue> Counted(CilRun run, IEnumerable<CilValue> items)
    {
        foreach (var item in items)
        {
            run.Execution.Work(1);
            yield return item;
        }
    }

    private static IEnumerable<CilValue> Walked(CilRun run, CilWalk walk)
    {
        try
        {
            while (walk.MoveNext(run.Execution))
            {
                run.Execution.Work(1);
                yield return walk.Current;
            }
        }
        finally
        {
            walk.Dispose(run.Execution);
        }
    }

    /// <summary>A guest class that is an IEnumerable&lt;T&gt; (an iterator, most often), through its own methods.</summary>
    private static IEnumerable<CilValue> Guest(CilRun run, CilObject source)
    {
        var made = CilSlot.Reference(run.Execution.Call(Method(source.Type, Enumerable, "GetEnumerator"), [CilExecution.This(source)]));
        if (made is CilWalk walk)
        {
            foreach (var value in Walked(run, walk))
            {
                yield return value;
            }

            yield break;
        }

        var enumerator = made as CilObject ?? throw CilFault.NullReference();
        var (move, current) = (Method(enumerator.Type, "System.Collections.IEnumerator", "MoveNext"), Method(enumerator.Type, Enumerator, "get_Current"));
        try
        {
            while (run.Execution.Call(move, [CilExecution.This(enumerator)]).AsInt32 != 0)
            {
                yield return run.Execution.Call(current, [CilExecution.This(enumerator)]);
            }
        }
        finally
        {
            run.Execution.Call(Method(enumerator.Type, "System.IDisposable", "Dispose"), [CilExecution.This(enumerator)]);
        }
    }

    /// <summary>What a guest type runs for a method of a built-in interface (of any element type).</summary>
    private static CilMethod Method(CilType type, string @interface, string name)
    {
        foreach (var (slot, implementation) in type.VirtualTable)
        {
            var declaring = slot.DeclaringType;
            if (slot.Name == name && declaring.IsInterface && declaring.Definition.IsNil
                && (declaring.FullName == @interface || (declaring.FullName.Length > @interface.Length && declaring.FullName[@interface.Length] == '<' && declaring.FullName.StartsWith(@interface, StringComparison.Ordinal))))
            {
                return implementation.IsVirtual && !implementation.DeclaringType.IsInterface
                    ? type.VirtualTable.GetValueOrDefault(implementation.Slot, implementation)
                    : implementation;
            }
        }

        throw CilFault.InvalidCast(type.FullName, @interface);
    }

    /// <summary>The runtime's default order: numbers by value, strings ordinally (as everywhere in the sandbox), tuples by their items; null first.</summary>
    public static int Compare(CilSlot type, CilValue a, CilValue b)
    {
        switch (type.Kind)
        {
            case CilSlotKind.R4 or CilSlotKind.R8:
                return CilSlot.Float(a).CompareTo(CilSlot.Float(b));
            case CilSlotKind.U4:
                return ((uint)CilSlot.Integer(a)).CompareTo((uint)CilSlot.Integer(b));
            case CilSlotKind.U8 or CilSlotKind.U:
                return ((ulong)CilSlot.Integer(a)).CompareTo((ulong)CilSlot.Integer(b));
            case < CilSlotKind.Object:
                return CilSlot.Integer(a).CompareTo(CilSlot.Integer(b));
        }

        switch (CilSlot.Reference(a), CilSlot.Reference(b))
        {
            case (null, null):
                return 0;
            case (null, _):
                return -1;
            case (_, null):
                return 1;
            case (string x, string y):
                return string.CompareOrdinal(x, y);
            case (IComparable x, IComparable y) when x.GetType() == y.GetType():
                return x.CompareTo(y);
            case (CilObject x, CilObject y) when x.Type == y.Type && x.Type.FullName.StartsWith(CilTuples.Name, StringComparison.Ordinal):
                foreach (var field in x.Type.InstanceFields)
                {
                    if (Compare(field.Slot, x.Fields[field.Index], y.Fields[field.Index]) is not 0 and var compared)
                    {
                        return compared;
                    }
                }

                return 0;
            default:
                throw new InvalidOperationException("Failed to compare two elements in the array.");
        }
    }

    public static void Sort<T>(T[] items, Comparison<T> compare)
    {
        try
        {
            Array.Sort(items, compare);
        }
        catch (InvalidOperationException wrapped) when (wrapped.InnerException is { } inner)
        {
            ExceptionDispatchInfo.Throw(inner); // the sort wraps what the comparison threw: a budget must stay a budget
        }
    }
}
