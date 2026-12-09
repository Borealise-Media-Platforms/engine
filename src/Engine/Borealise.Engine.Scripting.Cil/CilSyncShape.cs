// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

using System.Buffers;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// What of a guest type travels over the network, for owner-simulated objects: the fields marked with the host's
/// synced attribute (the owner sends them, the others apply them) and the methods marked with its callable attribute
/// (any player may ask for them to run, on whoever the game sends the call to). It only turns state and calls into
/// bytes and back; the game's transport carries them and decides who may send what.
/// </summary>
public sealed class CilSyncShape
{
    private readonly CilType _type;
    private readonly List<CilMethod> _callables;

    private CilSyncShape(CilType type, List<CilField> fields, List<CilMethod> callables, int maxLength)
    {
        (_type, Fields, _callables, MaxLength) = (type, fields, callables, maxLength);
    }

    /// <summary>The synced fields, in a fixed order (both sides load the same assembly).</summary>
    public IReadOnlyList<CilField> Fields { get; }

    /// <summary>The methods other players may call, in a fixed order; a call names one by its index.</summary>
    public IReadOnlyList<CilMethod> Callables => _callables;

    /// <summary>The longest string (in UTF-8 bytes) or array a read accepts.</summary>
    public int MaxLength { get; }

    /// <summary>
    /// The shape of a guest class: its fields (inherited too) with <paramref name="syncedAttribute"/> and its instance
    /// methods with <paramref name="callableAttribute"/> (attribute full names). Throws
    /// <see cref="CilVerificationException"/> when one of them has a type that cannot be sent, or a callable returns
    /// something (the caller never sees it).
    /// </summary>
    public static CilSyncShape Of(CilType type, string syncedAttribute, string callableAttribute, int maxLength = 4096)
    {
        ArgumentNullException.ThrowIfNull(type);
        var problems = new List<string>();
        var fields = type.InstanceFields.Where(f => f.Attributes.Contains(syncedAttribute)).ToList();
        foreach (var field in fields.Where(f => !CilWire.CanSend(f.Slot)))
        {
            problems.Add($"{field}: a synced field cannot be a {field.Slot.Name}; use numbers, bools, strings or arrays of them.");
        }

        var callables = new List<CilMethod>();
        for (var at = type; at is not null; at = at.BaseType)
        {
            callables.AddRange(at.MethodList.Where(m => m.Attributes.Contains(callableAttribute) && callables.TrueForAll(c => c.Name != m.Name)));
        }

        foreach (var method in callables)
        {
            if (method.IsStatic || method.Return is not null || method.ParameterSlots.Any(p => !CilWire.CanSend(p)))
            {
                problems.Add($"{method.DeclaringType}::{method.Name}: a network callable method is an instance method returning void, with numbers, bools, strings or arrays of them.");
            }
        }

        return problems.Count > 0 ? throw new CilVerificationException(problems) : new CilSyncShape(type, fields, callables, maxLength);
    }

    /// <summary>The synced fields' values.</summary>
    public byte[] WriteState(CilObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var output = new ArrayBufferWriter<byte>();
        foreach (var field in Fields)
        {
            CilWire.Write(output, field.Slot, target.Fields[field.Index]);
        }

        return output.WrittenSpan.ToArray();
    }

    /// <summary>Applies state another side wrote; all of it or, when the bytes are malformed, none (false).</summary>
    public bool TryReadState(CilObject target, ReadOnlySpan<byte> data)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!target.Type.IsAssignableTo(_type) || !TryRead(data, Fields.Select(f => f.Slot), out var values))
        {
            return false;
        }

        for (var i = 0; i < values.Length; i++)
        {
            target.Fields[Fields[i].Index] = values[i];
        }

        return true;
    }

    /// <summary>A call of one of the <see cref="Callables"/> with these arguments.</summary>
    public byte[] WriteCall(CilMethod method, params ReadOnlySpan<CilValue> arguments)
    {
        var index = _callables.IndexOf(method);
        if (index < 0 || arguments.Length != method.ParameterSlots.Length)
        {
            throw new ArgumentException($"{method} is not a network callable method taking {arguments.Length} arguments.", nameof(method));
        }

        var output = new ArrayBufferWriter<byte>();
        CilWire.Length(output, index);
        for (var i = 0; i < arguments.Length; i++)
        {
            CilWire.Write(output, method.ParameterSlots[i], method.ParameterSlots[i].Store(arguments[i]));
        }

        return output.WrittenSpan.ToArray();
    }

    /// <summary>
    /// A call a guest asked for by name, with its arguments boxed in an <c>object[]</c> (a <c>params</c> array): false
    /// when no callable has the name or an argument is not exactly of its parameter's type (an <c>int</c> for a
    /// <c>float</c> parameter too, as reflection would refuse it).
    /// </summary>
    public bool TryWriteCall(string name, object? arguments, out byte[] call)
    {
        call = [];
        var items = arguments switch
        {
            null => [],
            CilArray array => array.Items,
            _ => null,
        };
        if (items is null || _callables.Find(m => m.Name == name) is not { } method || items.Length != method.ParameterSlots.Length)
        {
            return false;
        }

        var values = new CilValue[items.Length];
        for (var i = 0; i < items.Length; i++)
        {
            if (!Unbox(method.ParameterSlots[i], items[i].Reference, out values[i]))
            {
                return false;
            }
        }

        call = WriteCall(method, values);
        return true;
    }

    private static bool Unbox(CilSlot slot, object? boxed, out CilValue value)
    {
        value = CilValue.Ref(boxed);
        if (!slot.IsPrimitive)
        {
            return boxed is null || slot.IsInstance(boxed);
        }

        if (boxed?.GetType() != slot.Host)
        {
            return false; // a guest enum boxes as its underlying number, so it matches its parameter here
        }

        value = slot.Unbox(boxed);
        return true;
    }

    /// <summary>Reads a call: which callable, and its arguments (without <c>this</c>); false when malformed.</summary>
    public bool TryReadCall(ReadOnlySpan<byte> data, out CilMethod? method, out CilValue[] arguments)
    {
        (method, arguments) = (null, []);
        var reader = new CilWireReader(data, MaxLength);
        if (!reader.Length(out var index) || index is not { } i || i >= Callables.Count)
        {
            return false;
        }

        if (!TryRead(data[reader.Position..], Callables[i].ParameterSlots, out arguments))
        {
            return false;
        }

        method = Callables[i];
        return true;
    }

    private bool TryRead(ReadOnlySpan<byte> data, IEnumerable<CilSlot> slots, out CilValue[] values)
    {
        var reader = new CilWireReader(data, MaxLength);
        var read = new List<CilValue>();
        foreach (var slot in slots)
        {
            if (!reader.Read(slot, out var value))
            {
                values = [];
                return false;
            }

            read.Add(value);
        }

        values = [.. read];
        return reader.AtEnd;
    }
}
