// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// One walk through a lazy sequence. A sequence made in one call may be walked in a later one (an iterator kept in a field), so what runs guest
/// code asks here which call that is now.
/// </summary>
internal sealed class CilRun(CilExecution execution)
{
    public CilExecution Execution { get; set; } = execution;

    public CilValue Call(CilCallback function, CilSlot result, params ReadOnlySpan<CilValue> arguments) => result.Store(Execution.Invoke(function, arguments));

    public bool True(CilCallback test, params ReadOnlySpan<CilValue> arguments) => Execution.Invoke(test, arguments) is { Kind: CilKind.Int32, AsInt32: not 0 };
}

/// <summary>What an IEnumerator of a host object is to the guest.</summary>
internal abstract class CilWalk(CilSlot element)
{
    public CilSlot Element { get; } = element;

    public CilValue Current { get; protected set; }

    public abstract bool MoveNext(CilExecution execution);

    public virtual void Dispose(CilExecution execution)
    {
    }
}

/// <summary>
/// A lazy sequence of LINQ: nothing runs until it is walked, and each walk runs it afresh, as in the runtime. Every value it gives counts as
/// some instructions, and every sequence in a sequence as a nested call, so neither an endless nor a bottomless one gets past the budgets.
/// </summary>
internal class CilSequence(CilSlot element, Func<CilRun, IEnumerable<CilValue>> open, string? typeName = null) : ICilTyped
{
    /// <summary>What a value that passes through one step of a query costs, in instructions.</summary>
    private const int Step = 4;

    public string TypeName { get; } = typeName ?? CilSequences.EnumerableOf(element.Name);

    public CilSlot Element { get; } = element;

    public IEnumerable<CilValue> Items(CilRun run)
    {
        IEnumerator<CilValue>? items = null;
        try
        {
            while (true)
            {
                CilValue value;
                var execution = run.Execution;
                execution.Enter();
                try
                {
                    execution.Work(Step);
                    items ??= open(run).GetEnumerator();
                    if (!items.MoveNext())
                    {
                        yield break;
                    }

                    value = items.Current;
                }
                finally
                {
                    execution.Leave();
                }

                yield return value;
            }
        }
        finally
        {
            items?.Dispose();
        }
    }
}

/// <summary>An <c>IGrouping&lt;TKey, TElement&gt;</c>.</summary>
internal sealed class CilGrouping(CilValue key, CilSlot keyType, CilSlot element, List<CilValue> values)
    : CilSequence(element, _ => values, NameOf(keyType, element))
{
    public CilValue Key { get; } = key;

    public List<CilValue> Values { get; } = values;

    public static string NameOf(CilSlot key, CilSlot element) => $"System.Linq.IGrouping`2<{key.Name},{element.Name}>";
}

/// <summary>An <c>IOrderedEnumerable&lt;T&gt;</c>: sorted by its first key, then by the next ones, equal elements in the order they came.</summary>
internal sealed class CilOrdered(CilSlot element, object source, CilOrdered.By[] keys)
    : CilSequence(element, run => Sorted(run, source, keys), $"System.Linq.IOrderedEnumerable`1<{element.Name}>")
{
    /// <param name="Key">Null: the element itself.</param>
    public readonly record struct By(CilCallback? Key, CilSlot Type, bool Descending);

    public CilOrdered Then(By next) => new(Element, source, [.. keys, next]);

    private static IEnumerable<CilValue> Sorted(CilRun run, object source, By[] keys)
    {
        var items = CilSequences.Open(run, source).ToList();
        run.Execution.Charge((long)items.Count * (keys.Length + 1));
        var by = Array.ConvertAll(keys, k => k.Key is { } key ? items.ConvertAll(v => run.Call(key, k.Type, v)) : items);
        var order = Enumerable.Range(0, items.Count).ToArray();
        CilSequences.Sort(order, (a, b) =>
        {
            run.Execution.Work(2);
            for (var i = 0; i < keys.Length; i++)
            {
                if (CilSequences.Compare(keys[i].Type, by[i][a], by[i][b]) is not 0 and var compared)
                {
                    return keys[i].Descending ? -Math.Sign(compared) : compared;
                }
            }

            return a.CompareTo(b);
        });
        foreach (var index in order)
        {
            yield return items[index];
        }
    }
}

/// <summary>Walks a source for the guest, through its IEnumerator.</summary>
internal sealed class CilSequenceWalk : CilWalk
{
    private readonly CilRun _run;
    private readonly IEnumerator<CilValue> _items;

    public CilSequenceWalk(CilExecution execution, object source, CilSlot element)
        : base(element)
    {
        _run = new CilRun(execution);
        _items = CilSequences.Open(_run, source).GetEnumerator();
    }

    public override bool MoveNext(CilExecution execution)
    {
        _run.Execution = execution;
        var moved = _items.MoveNext();
        Current = moved ? _items.Current : default;
        return moved;
    }

    public override void Dispose(CilExecution execution)
    {
        _run.Execution = execution;
        _items.Dispose();
    }
}
