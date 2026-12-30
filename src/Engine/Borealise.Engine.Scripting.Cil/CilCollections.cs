// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// Keys and elements compared as the runtime's default comparer does: primitives by value, strings ordinally, guest
/// objects through their Equals and GetHashCode overrides (so it needs the call that runs them).
/// </summary>
internal sealed class CilValueComparer(CilSlot type) : IEqualityComparer<CilValue>
{
    public CilSlot Type => type;

    private CilExecution? _execution;

    /// <summary>The call that runs the guest's overrides: the walk's (<see cref="Run"/>), or the one set.</summary>
    public CilExecution? Execution { get => Run?.Execution ?? _execution; set => _execution = value; }

    public CilRun? Run { get; init; }

    public bool Equals(CilValue x, CilValue y) => type.IsPrimitive
        ? type.Box(x).Equals(type.Box(y))
        : x.Reference is null ? y.Reference is null : Execution!.ValueEquals(x.Reference, y.Reference);

    public int GetHashCode(CilValue value) => type.IsPrimitive
        ? type.Box(value).GetHashCode()
        : value.Reference is null ? 0 : Execution!.HashCode(value.Reference);
}

/// <summary>
/// What every guest collection shares: its instantiated type name (casts check it), a version enumerators check, and a
/// guard that refuses to re-enter a collection while it runs guest code (a guest Equals changing the dictionary it is
/// a key of could otherwise leave the runtime's collection in a state it loops on).
/// </summary>
internal abstract class CilCollection(CilSlot type) : ICilTyped
{
    private bool _busy;

    public string TypeName { get; } = type.Name;

    public CilSlot Type { get; } = type;

    public int Version { get; private set; }

    public abstract int Count { get; }

    /// <summary>Before a change: one more value against the budget, the count against the array limit.</summary>
    public void Changing(CilExecution execution, int added)
    {
        Version++;
        if (added > 0)
        {
            execution.Charge(added);
            execution.CheckLength(Count + added);
        }
    }

    /// <summary>Marks the collection busy while guest code runs inside it; dispose to end.</summary>
    public Scope Enter()
    {
        if (_busy)
        {
            throw new InvalidOperationException("Operations that change non-concurrent collections must have exclusive access.");
        }

        _busy = true;
        return new Scope(this);
    }

    public readonly struct Scope(CilCollection collection) : IDisposable
    {
        public void Dispose() => collection._busy = false;
    }

    /// <summary>The values a foreach goes through, as they are now.</summary>
    public abstract IEnumerable<CilValue> Items();
}

internal sealed class CilList(CilSlot type) : CilCollection(type)
{
    public List<CilValue> Values { get; } = [];

    public override int Count => Values.Count;

    public override IEnumerable<CilValue> Items() => Values;
}

internal sealed class CilMap : CilCollection
{
    public CilMap(CilSlot type)
        : base(type)
    {
        Comparer = new CilValueComparer(type.TypeArguments[0]);
        Values = new Dictionary<CilValue, CilValue>(Comparer);
    }

    /// <summary>What it is a sequence of: <c>KeyValuePair&lt;TKey, TValue&gt;</c>.</summary>
    public CilSlot Pair => field ??= CilSlot.HostReference($"System.Collections.Generic.KeyValuePair`2<{Type.TypeArguments[0].Name},{Type.TypeArguments[1].Name}>", typeof(CilPair), [.. Type.TypeArguments]);

    public CilValueComparer Comparer { get; }

    public Dictionary<CilValue, CilValue> Values { get; }

    public override int Count => Values.Count;

    /// <summary>Key-value pairs; <see cref="Keys"/> and <see cref="Values"/> views enumerate through the map.</summary>
    public override IEnumerable<CilValue> Items() => Values.Select(p => CilValue.Ref(new CilPair(p.Key, p.Value)));
}

internal sealed class CilSet : CilCollection
{
    public CilSet(CilSlot type)
        : base(type)
    {
        Comparer = new CilValueComparer(type.TypeArguments[0]);
        Values = new HashSet<CilValue>(Comparer);
    }

    public CilValueComparer Comparer { get; }

    public HashSet<CilValue> Values { get; }

    public override int Count => Values.Count;

    public override IEnumerable<CilValue> Items() => Values;
}

/// <summary>A Queue (first in, first out) or a Stack (last in, first out).</summary>
internal sealed class CilLine(CilSlot type, bool isStack) : CilCollection(type)
{
    public LinkedList<CilValue> Values { get; } = [];

    public bool IsStack { get; } = isStack;

    public override int Count => Values.Count;

    public override IEnumerable<CilValue> Items() => IsStack ? Values.Reverse() : Values;
}

/// <summary>A dictionary's Keys or Values: a view that enumerates and counts through the dictionary.</summary>
internal sealed record CilMapView(CilMap Map, bool Keys);

/// <summary>A <c>KeyValuePair&lt;TKey, TValue&gt;</c>: immutable, so a reference stands in for the struct.</summary>
internal sealed record CilPair(CilValue Key, CilValue Value);

/// <summary>
/// A collection's enumerator (a struct in the runtime; it is only ever used in place by foreach). It fails when the
/// collection changes under it, as the runtime's do.
/// </summary>
internal sealed class CilEnumerator(CilCollection source, IEnumerable<CilValue> items, CilSlot? element = null) : CilWalk(element ?? CilSequences.ElementOf(source)!)
{
    private readonly IEnumerator<CilValue> _items = items.GetEnumerator();
    private readonly int _version = source.Version;

    public CilEnumerator(CilMapView view)
        : this(view.Map, view.Keys ? view.Map.Values.Keys : view.Map.Values.Values, CilSequences.ElementOf(view))
    {
    }

    public override bool MoveNext(CilExecution execution) => MoveNext();

    public bool MoveNext()
    {
        if (source.Version != _version)
        {
            throw new InvalidOperationException("Collection was modified; enumeration operation may not execute.");
        }

        var moved = _items.MoveNext();
        Current = moved ? _items.Current : default;
        return moved;
    }
}
