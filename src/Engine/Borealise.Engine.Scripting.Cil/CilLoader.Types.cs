// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

using System.Reflection;
using System.Reflection.Metadata;

namespace Borealise.Engine.Scripting.Cil;

internal sealed partial class CilLoader
{
    private static readonly Dictionary<string, CilSlot> Primitives = new[]
    {
        CilSlot.Boolean, CilSlot.Char, CilSlot.SByte, CilSlot.Byte, CilSlot.Int16, CilSlot.UInt16, CilSlot.Int32,
        CilSlot.UInt32, CilSlot.Int64, CilSlot.UInt64, CilSlot.IntPtr, CilSlot.UIntPtr, CilSlot.Single, CilSlot.Double,
        CilSlot.Object, CilSlot.String,
    }.ToDictionary(s => s.Name, StringComparer.Ordinal);

    /// <summary>The base class (a guest class, a built-in exception or a host base class) and every interface, through bases and interfaces.</summary>
    private void LinkType(CilType type)
    {
        var definition = _md.GetTypeDefinition(type.Definition);
        if (!definition.BaseType.IsNil && Sig(definition.BaseType) is var baseSig
            && baseSig.Name is not ("System.Object" or "System.ValueType" or "System.Enum"))
        {
            var baseSlot = Slot(baseSig);
            if (baseSlot?.Guest is { IsValueType: false, IsInterface: false } baseType && Require(baseType, CilTypePhase.Linked))
            {
                type.BaseType = baseType;
                type.Interfaces.AddRange(baseType.Interfaces);
            }
            else if (baseSlot is not null)
            {
                Problem($"it derives from {baseSig.Name}, which scripts cannot.");
            }
        }

        foreach (var implementation in definition.GetInterfaceImplementations())
        {
            var sig = Sig(_md.GetInterfaceImplementation(implementation).Interface);
            var slot = Slot(sig);
            if (slot?.Guest is { IsInterface: true } @interface && Require(@interface, CilTypePhase.Linked))
            {
                type.Interfaces.Add(@interface);
                type.Interfaces.AddRange(@interface.Interfaces);
            }
            else if (slot is not null)
            {
                Problem($"it implements {sig.Name}; scripts implement only their own interfaces for now.");
            }
        }

        var distinct = type.Interfaces.Distinct().ToList();
        type.Interfaces.Clear();
        type.Interfaces.AddRange(distinct);
    }

    private void LayOutFields(CilType type)
    {
        if (type.BaseType is { } baseType && Require(baseType, CilTypePhase.LaidOut))
        {
            type.InstanceFields.AddRange(baseType.InstanceFields);
        }

        foreach (var fieldHandle in _md.GetTypeDefinition(type.Definition).GetFields())
        {
            var definition = _md.GetFieldDefinition(fieldHandle);
            if ((definition.Attributes & FieldAttributes.Literal) != 0 || (type.IsEnum && (definition.Attributes & FieldAttributes.Static) == 0))
            {
                continue; // constants live in the IL that uses them; an enum's value__ is the enum itself
            }

            var slot = Slot(definition.DecodeSignature(CilSignatureProvider.Instance, _context)) ?? CilSlot.Object;
            var isStatic = (definition.Attributes & FieldAttributes.Static) != 0;
            var field = new CilField(type, _md.GetString(definition.Name), isStatic, slot)
            {
                Index = isStatic ? type.StaticFields.Count : type.InstanceFields.Count,
                Definition = fieldHandle,
                Attributes = AttributeNames(definition.GetCustomAttributes()),
            };
            if ((definition.Attributes & FieldAttributes.HasFieldRVA) != 0)
            {
                field.Data = FieldData(definition, slot);
            }

            type.AddField(field);
            if (type.Context.Type.IsEmpty)
            {
                _fields[fieldHandle] = field;
            }
        }
    }

    /// <summary>A struct may not hold itself, directly or through other structs.</summary>
    private void CheckNesting(CilType type, HashSet<CilType> enclosing)
    {
        if (!enclosing.Add(type))
        {
            _where = type.FullName;
            Problem("it contains itself.");
            return;
        }

        foreach (var field in type.InstanceFields)
        {
            if (field.Slot is { Kind: CilSlotKind.Struct, Guest: { } nested })
            {
                CheckNesting(nested, enclosing);
            }
        }

        enclosing.Remove(type);
    }

    private byte[]? FieldData(FieldDefinition definition, CilSlot slot)
    {
        var size = slot.Kind switch
        {
            CilSlotKind.Bool or CilSlotKind.I1 or CilSlotKind.U1 => 1,
            CilSlotKind.Char or CilSlotKind.I2 or CilSlotKind.U2 => 2,
            CilSlotKind.I4 or CilSlotKind.U4 or CilSlotKind.R4 => 4,
            CilSlotKind.I8 or CilSlotKind.U8 or CilSlotKind.R8 => 8,
            CilSlotKind.Struct when !slot.Guest!.Definition.IsNil => _md.GetTypeDefinition(slot.Guest.Definition).GetLayout().Size,
            _ => 0,
        };
        var rva = definition.GetRelativeVirtualAddress();
        var block = _pe.GetSectionData(rva);
        if (size <= 0 || block.Length < size)
        {
            Problem($"the initial data of {_md.GetString(definition.Name)} is not readable.");
            return null;
        }

        return block.GetContent(0, size).ToArray();
    }

    /// <summary>What a storage location of this type is; null (with a problem) when the guest may not use the type.</summary>
    private CilSlot? Slot(CilSig sig)
    {
        if (sig is ArraySig or ByRefSig or GenericSig && _slots.TryGetValue(sig.Name, out var known))
        {
            return known;
        }

        switch (sig)
        {
            case UnsupportedSig unsupported:
                Problem($"{unsupported.Display}: {unsupported.Reason}.");
                return null;
            case GenericParameterSig parameter:
                Problem($"it uses the generic parameter {parameter.Name} where no type argument is known.");
                return null;
            case PrimitiveSig { Code: PrimitiveTypeCode.Void }:
                return null;
            case ArraySig array:
                return Slot(array.Element) is { Kind: not CilSlotKind.Address } element ? Cached(sig.Name, () => CilSlot.ArrayOf(element)) : null;
            case ByRefSig byRef:
                return Slot(byRef.Element) is { Kind: not CilSlotKind.Address } target ? Cached(sig.Name, () => CilSlot.ByRef(target)) : null;
            case GenericSig generic:
                return GenericSlot(generic);
        }

        if (Primitives.TryGetValue(sig.Name, out var primitive))
        {
            return primitive;
        }

        var named = (NamedSig)sig;
        if (named.Handle.Kind == HandleKind.TypeDefinition && _delegates.ContainsKey((TypeDefinitionHandle)named.Handle))
        {
            return Cached(sig.Name, () => CilSlot.HostReference(named.FullName, typeof(CilCallback)));
        }

        if (named.Handle.Kind == HandleKind.TypeDefinition)
        {
            var handle = (TypeDefinitionHandle)named.Handle;
            return !_attributes.Contains(handle) && Instance(handle, []) is { } guest
                ? Cached(guest.FullName, () => CilSlot.GuestType(guest))
                : null;
        }

        if ((CilBuiltins.Find(named.FullName) ?? _host.HostBaseClass(named.FullName)) is { } builtinType)
        {
            return Cached(sig.Name, () => CilSlot.GuestType(builtinType));
        }

        if (_host.HostType(named.FullName) is { } host)
        {
            return Cached(sig.Name, () => CilSlot.HostReference(named.FullName, host));
        }

        Problem($"it uses {named.FullName}, which scripts cannot.");
        return null;
    }

    /// <summary>A guest generic type instantiates; a host one must be named by the host (closed or open).</summary>
    private CilSlot? GenericSlot(GenericSig generic)
    {
        if (generic.Definition is NamedSig { Handle.Kind: HandleKind.TypeDefinition } definition && !_delegates.ContainsKey((TypeDefinitionHandle)definition.Handle))
        {
            var handle = (TypeDefinitionHandle)definition.Handle;
            return !_attributes.Contains(handle) && Instance(handle, generic.Arguments) is { } guest
                ? Cached(guest.FullName, () => CilSlot.GuestType(guest))
                : null;
        }

        if (BuiltinGeneric(generic) is { } builtin)
        {
            return Cached(generic.Name, () => CilSlot.GuestType(builtin));
        }

        var host = _host.HostType(generic.Name) ?? _host.HostType(generic.Definition.Name)
            ?? (generic.Definition is NamedSig { Handle.Kind: HandleKind.TypeDefinition } ? typeof(CilCallback) : null);
        if (host is null)
        {
            Problem($"it uses {generic.Name}, which scripts cannot.");
            return null;
        }

        if (!TypeArguments(generic.Arguments))
        {
            return null;
        }

        var arguments = generic.Arguments.Select(a => Slot(a)!).ToArray();
        return Cached(generic.Name, () => CilSlot.HostReference(generic.Name, host, arguments));
    }

    private CilSlot Cached(string name, Func<CilSlot> create)
    {
        if (!_slots.TryGetValue(name, out var slot))
        {
            _slots[name] = slot = create();
        }

        return slot;
    }

    /// <summary>A type token as the current method or type reads it (its generic parameters are its type arguments).</summary>
    /// <summary>The full names of the attributes on a member (<c>Game.SyncedAttribute</c>): metadata a host may read, never run.</summary>
    private string[] AttributeNames(CustomAttributeHandleCollection attributes) => [.. attributes.Select(handle =>
    {
        var constructor = _md.GetCustomAttribute(handle).Constructor;
        return constructor.Kind switch
        {
            HandleKind.MethodDefinition => CilSignatureProvider.TypeName(_md, _md.GetMethodDefinition((MethodDefinitionHandle)constructor).GetDeclaringType()),
            HandleKind.MemberReference => Sig(_md.GetMemberReference((MemberReferenceHandle)constructor).Parent).Name,
            _ => "",
        };
    })];

    private CilSig Sig(EntityHandle handle) => handle.Kind switch
    {
        HandleKind.TypeDefinition => CilSignatureProvider.Instance.GetTypeFromDefinition(_md, (TypeDefinitionHandle)handle, 0),
        HandleKind.TypeReference => CilSignatureProvider.Instance.GetTypeFromReference(_md, (TypeReferenceHandle)handle, 0),
        HandleKind.TypeSpecification => CilSignatureProvider.Instance.GetTypeFromSpecification(_md, _context, (TypeSpecificationHandle)handle, 0),
        _ => new UnsupportedSig("a type", "it is not a type"),
    };
}
