// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-24.

using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// The bytes of values that cross the network: primitives little-endian, strings as UTF-8 and arrays with a length
/// first (0 for null, else the length plus one). Reading never trusts the bytes: lengths are bounded, and a value that
/// does not fit its type fails the read.
/// </summary>
internal static class CilWire
{
    /// <summary>Whether values of the type can be sent: primitives (enums too), strings, and arrays of those.</summary>
    public static bool CanSend(CilSlot slot) =>
        Scalar(slot) || (slot.Element is { } element && Scalar(element));

    private static bool Scalar(CilSlot slot) => (slot.IsPrimitive && slot.Kind is not (CilSlotKind.I or CilSlotKind.U)) || slot.Name == "System.String";

    public static void Write(ArrayBufferWriter<byte> output, CilSlot slot, CilValue value)
    {
        if (slot.Element is { } element)
        {
            var array = CilSlot.Reference(value) as CilArray;
            Length(output, array?.Length);
            foreach (var item in array?.Items ?? [])
            {
                Write(output, element, item);
            }

            return;
        }

        var span = output.GetSpan(8);
        switch (slot.Kind)
        {
            case CilSlotKind.Bool or CilSlotKind.I1 or CilSlotKind.U1:
                span[0] = (byte)value.AsInt32;
                output.Advance(1);
                break;
            case CilSlotKind.Char or CilSlotKind.I2 or CilSlotKind.U2:
                BinaryPrimitives.WriteInt16LittleEndian(span, (short)value.AsInt32);
                output.Advance(2);
                break;
            case CilSlotKind.I4 or CilSlotKind.U4:
                BinaryPrimitives.WriteInt32LittleEndian(span, value.AsInt32);
                output.Advance(4);
                break;
            case CilSlotKind.R4:
                BinaryPrimitives.WriteSingleLittleEndian(span, (float)value.AsDouble);
                output.Advance(4);
                break;
            case CilSlotKind.I8 or CilSlotKind.U8:
                BinaryPrimitives.WriteInt64LittleEndian(span, value.AsInt64);
                output.Advance(8);
                break;
            case CilSlotKind.R8:
                BinaryPrimitives.WriteDoubleLittleEndian(span, value.AsDouble);
                output.Advance(8);
                break;
            default:
                var text = CilSlot.Reference(value) as string;
                Length(output, text is null ? null : Encoding.UTF8.GetByteCount(text));
                if (text is not null)
                {
                    Encoding.UTF8.GetBytes(text, output);
                }

                break;
        }
    }

    public static void Length(ArrayBufferWriter<byte> output, int? length)
    {
        var value = (uint)(length is { } n ? n + 1 : 0);
        do
        {
            var next = value >> 7;
            output.GetSpan(1)[0] = (byte)((value & 0x7Fu) | (next != 0 ? 0x80u : 0u));
            output.Advance(1);
            value = next;
        }
        while (value != 0);
    }
}

/// <summary>Reads what <see cref="CilWire"/> wrote; any malformed or oversized value makes <see cref="Read"/> false.</summary>
internal ref struct CilWireReader(ReadOnlySpan<byte> data, int maxLength)
{
    private readonly ReadOnlySpan<byte> _data = data;
    private int _position;

    public readonly bool AtEnd => _position == _data.Length;

    public readonly int Position => _position;

    public bool Read(CilSlot slot, out CilValue value)
    {
        value = default;
        if (slot.Element is { } element)
        {
            if (!Length(out var count))
            {
                return false;
            }

            if (count is not { } length)
            {
                value = CilValue.Null;
                return true;
            }

            var items = new CilValue[length];
            for (var i = 0; i < items.Length; i++)
            {
                if (!Read(element, out items[i]))
                {
                    return false;
                }
            }

            value = CilValue.Ref(new CilArray(element, items));
            return true;
        }

        if (slot.Name == "System.String")
        {
            if (!Length(out var bytes) || (bytes is { } n && !Take(n, out _)))
            {
                return false;
            }

            value = bytes is { } size ? CilValue.Ref(Encoding.UTF8.GetString(_data.Slice(_position - size, size))) : CilValue.Null;
            return true;
        }

        var width = slot.Kind switch
        {
            CilSlotKind.Bool or CilSlotKind.I1 or CilSlotKind.U1 => 1,
            CilSlotKind.Char or CilSlotKind.I2 or CilSlotKind.U2 => 2,
            CilSlotKind.I4 or CilSlotKind.U4 or CilSlotKind.R4 => 4,
            _ => 8,
        };
        if (!Take(width, out var raw))
        {
            return false;
        }

        value = slot.Kind switch
        {
            CilSlotKind.R4 => CilValue.R4(BinaryPrimitives.ReadSingleLittleEndian(raw)),
            CilSlotKind.R8 => CilValue.R8(BinaryPrimitives.ReadDoubleLittleEndian(raw)),
            CilSlotKind.I8 or CilSlotKind.U8 => CilValue.I8(BinaryPrimitives.ReadInt64LittleEndian(raw)),
            CilSlotKind.Bool => CilValue.Bool(raw[0] != 0),
            _ => slot.Store(CilValue.I4(width switch { 1 => raw[0], 2 => BinaryPrimitives.ReadInt16LittleEndian(raw), _ => BinaryPrimitives.ReadInt32LittleEndian(raw) })),
        };
        return true;
    }

    /// <summary>A length (null for a null value), at most the limit and no more than the bytes left could hold.</summary>
    public bool Length(out int? length) => Index(out length) && (length is not { } known || (known <= maxLength && known <= _data.Length - _position));

    /// <summary>A number written as a length is, but not one of what follows (a callable's place in the list); null for null.</summary>
    public bool Index(out int? length)
    {
        length = null;
        uint value = 0;
        for (var shift = 0; ; shift += 7)
        {
            if (shift > 28 || !Take(1, out var b))
            {
                return false;
            }

            value |= (uint)(b[0] & 0x7F) << shift;
            if ((b[0] & 0x80) == 0)
            {
                break;
            }
        }

        if (value == 0)
        {
            return true;
        }

        length = (int)Math.Min(value - 1, int.MaxValue);
        return true;
    }

    private bool Take(int count, out ReadOnlySpan<byte> bytes)
    {
        bytes = default;
        if (count > _data.Length - _position)
        {
            return false;
        }

        bytes = _data.Slice(_position, count);
        _position += count;
        return true;
    }
}
