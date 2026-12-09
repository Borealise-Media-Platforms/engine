// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>An instance of a guest class, or the value of a guest struct (copied whenever it is stored).</summary>
public sealed class CilObject
{
    internal CilObject(CilType type, CilValue[] fields)
    {
        Type = type;
        Fields = fields;
    }

    public CilType Type { get; }

    internal CilValue[] Fields { get; }

    /// <summary>A field's value by name, for hosts and tests.</summary>
    public CilValue this[string field] => Fields[Type.InstanceField(field).Index];

    internal CilObject Copy()
    {
        var fields = (CilValue[])Fields.Clone();
        for (var i = 0; i < fields.Length; i++)
        {
            if (fields[i].Reference is CilObject { Type.IsValueType: true } nested)
            {
                fields[i] = CilValue.Ref(nested.Copy());
            }
        }

        return new CilObject(Type, fields);
    }

    public override string ToString() => Type.FullName;
}

/// <summary>
/// A host object of an instantiated generic type (a <c>List&lt;int&gt;</c>), which knows its type arguments so that a cast
/// to <c>List&lt;string&gt;</c> fails as it does in the runtime.
/// </summary>
public interface ICilTyped
{
    /// <summary>The full name of the type the guest created, as signatures spell it.</summary>
    string TypeName { get; }
}

/// <summary>A guest array: a single-dimensional, zero-based vector of one element type.</summary>
public sealed class CilArray
{
    internal CilArray(CilSlot element, CilValue[] items)
    {
        Element = element;
        Items = items;
    }

    internal CilSlot Element { get; }

    internal CilValue[] Items { get; }

    public int Length => Items.Length;

    public CilValue this[int index] => Items[index];
}

/// <summary>A managed pointer: to a local, an argument, a field, a static or an array element.</summary>
public sealed class CilAddress
{
    private readonly CilValue[] _storage;
    private readonly int _index;
    private readonly CilSlot _slot;

    internal CilAddress(CilValue[] storage, int index, CilSlot slot)
    {
        (_storage, _index, _slot) = (storage, index, slot);
    }

    /// <summary>The value at the address (a guest struct itself, not a copy, so stores through it reach the location).</summary>
    public CilValue Load() => _storage[_index];

    public void Store(CilValue value) => _storage[_index] = _slot.Store(value);

    internal bool SameAs(CilAddress other) => ReferenceEquals(_storage, other._storage) && _index == other._index;
}
