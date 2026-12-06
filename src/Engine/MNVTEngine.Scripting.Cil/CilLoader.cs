// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-06.

using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace MNVTEngine.Scripting.Cil;

/// <summary>
/// Reads a guest assembly and checks all of it before anything runs: every type, signature and IL body. A guest may
/// define classes, structs, enums and interfaces of its own and use only what the <see cref="CilHost"/> binds; any
/// other reference (files, reflection, threads, P/Invoke, pointers) is a problem, and one problem rejects the assembly.
/// </summary>
internal sealed partial class CilLoader
{
    private static readonly Dictionary<string, CilSlot> Primitives = new[]
    {
        CilSlot.Boolean, CilSlot.Char, CilSlot.SByte, CilSlot.Byte, CilSlot.Int16, CilSlot.UInt16, CilSlot.Int32,
        CilSlot.UInt32, CilSlot.Int64, CilSlot.UInt64, CilSlot.IntPtr, CilSlot.UIntPtr, CilSlot.Single, CilSlot.Double,
        CilSlot.Object, CilSlot.String,
    }.ToDictionary(s => s.Name, StringComparer.Ordinal);

    /// <summary>Deeper inheritance is refused; a crafted assembly could also make a class its own base.</summary>
    private const int MaxInheritanceDepth = 64;

    private readonly PEReader _pe;
    private readonly MetadataReader _md;
    private readonly CilHost _host;
    private readonly List<string> _problems = [];
    private readonly Dictionary<TypeDefinitionHandle, CilType> _types = [];
    private readonly Dictionary<FieldDefinitionHandle, CilField> _fields = [];
    private readonly Dictionary<MethodDefinitionHandle, CilMethod> _methods = [];
    private readonly Dictionary<string, CilSlot> _slots = new(StringComparer.Ordinal);
    private readonly HashSet<TypeDefinitionHandle> _attributes = [];
    private string _where = "";

    private CilLoader(PEReader pe, CilHost host)
    {
        _pe = pe;
        _md = pe.GetMetadataReader();
        _host = host;
    }

    public static IReadOnlyList<CilType> Load(byte[] image, CilHost host)
    {
        try
        {
            using var pe = new PEReader(ImmutableArray.Create(image));
            if (!pe.HasMetadata)
            {
                throw new CilVerificationException(["It is not a .NET assembly."]);
            }

            var loader = new CilLoader(pe, host);
            var types = loader.LoadAll();
            return loader._problems.Count == 0 ? types : throw new CilVerificationException(loader._problems.Distinct().ToList());
        }
        catch (Exception exception) when (exception is BadImageFormatException or ArgumentException or InvalidCastException or InvalidOperationException or OverflowException)
        {
            // System.Reflection.Metadata reports corrupt tables and tokens with these; the image is untrusted input.
            throw new CilVerificationException([$"It is not a valid .NET assembly: {exception.Message}"]);
        }
    }

    private List<CilType> LoadAll()
    {
        foreach (var handle in _md.TypeDefinitions)
        {
            DeclareType(handle);
        }

        var ordered = _types.Keys.OrderBy(Depth).ToList(); // base classes first, so derived ones extend their layout
        foreach (var handle in ordered)
        {
            LinkType(handle);
        }

        CloseInterfaces(ordered.Select(h => _types[h]).ToList());
        foreach (var handle in ordered)
        {
            LayOutFields(handle);
        }

        var before = _problems.Count;
        foreach (var handle in ordered)
        {
            CheckNesting(_types[handle], []);
        }

        if (_problems.Count > before)
        {
            return []; // a struct that holds itself would recurse forever when created
        }

        foreach (var handle in ordered)
        {
            DeclareMethods(handle);
        }

        foreach (var handle in ordered)
        {
            BuildVirtualTable(handle);
        }

        foreach (var (handle, method) in _methods)
        {
            _where = method.ToString();
            DecodeBody(handle, method);
        }

        return ordered.Select(h => _types[h]).ToList();
    }

    private void Problem(string what) => _problems.Add(_where.Length == 0 ? what : $"{_where}: {what}");

    private void DeclareType(TypeDefinitionHandle handle)
    {
        var type = _md.GetTypeDefinition(handle);
        var name = CilSignatureProvider.TypeName(_md, handle);
        _where = name;
        var baseName = BaseName(type);
        if (baseName is "System.Attribute")
        {
            _attributes.Add(handle); // the compiler's embedded attributes: metadata only, never run
            return;
        }

        if (type.GetGenericParameters().Count > 0)
        {
            Problem("generic types are not supported yet.");
        }

        if (baseName is not (null or "System.Object" or "System.ValueType" or "System.Enum") && CilBuiltins.Find(baseName) is not { IsInterface: false }
            && (type.BaseType.IsNil || type.BaseType.Kind != HandleKind.TypeDefinition))
        {
            Problem(baseName == "System.MulticastDelegate"
                ? "delegates (lambdas, events) are not supported yet."
                : $"it derives from {baseName}, which scripts cannot.");
        }

        if (_types.Values.Any(t => t.FullName == name))
        {
            Problem("the assembly defines this type twice.");
            return;
        }

        var isInterface = (type.Attributes & TypeAttributes.Interface) != 0;
        _types[handle] = new CilType(name, baseName is "System.ValueType" or "System.Enum", isInterface);
    }

    private string? BaseName(TypeDefinition type) => type.BaseType.IsNil ? null : type.BaseType.Kind switch
    {
        HandleKind.TypeReference => CilSignatureProvider.TypeName(_md, (TypeReferenceHandle)type.BaseType),
        HandleKind.TypeDefinition => CilSignatureProvider.TypeName(_md, (TypeDefinitionHandle)type.BaseType),
        HandleKind.TypeSpecification => "a generic type",
        _ => null,
    };

    private int Depth(TypeDefinitionHandle handle)
    {
        var depth = 0;
        for (var type = _md.GetTypeDefinition(handle); !type.BaseType.IsNil && type.BaseType.Kind == HandleKind.TypeDefinition && depth <= MaxInheritanceDepth; depth++)
        {
            type = _md.GetTypeDefinition((TypeDefinitionHandle)type.BaseType);
        }

        return depth;
    }

    private void LinkType(TypeDefinitionHandle handle)
    {
        var definition = _md.GetTypeDefinition(handle);
        var type = _types[handle];
        _where = type.FullName;
        if (Depth(handle) > MaxInheritanceDepth)
        {
            Problem($"its base classes go deeper than {MaxInheritanceDepth} or form a cycle.");
        }
        else if (!definition.BaseType.IsNil && definition.BaseType.Kind == HandleKind.TypeDefinition)
        {
            type.BaseType = GuestType((TypeDefinitionHandle)definition.BaseType);
        }
        else if (BaseName(definition) is { } baseName && CilBuiltins.Find(baseName) is { IsInterface: false } builtin)
        {
            type.BaseType = builtin; // a guest exception
        }

        foreach (var implementation in definition.GetInterfaceImplementations())
        {
            var @interface = _md.GetInterfaceImplementation(implementation).Interface;
            if (@interface.Kind == HandleKind.TypeDefinition && GuestType((TypeDefinitionHandle)@interface) is { } guest)
            {
                type.Interfaces.Add(guest);
                type.Interfaces.AddRange(guest.Interfaces.Except(type.Interfaces).ToList());
            }
            else if (@interface.Kind == HandleKind.TypeReference && CilBuiltins.Find(Sig(@interface).Name) is { IsInterface: true } builtin)
            {
                type.Interfaces.Add(builtin);
            }
            else if (@interface.Kind != HandleKind.TypeDefinition)
            {
                Problem($"it implements {Sig(@interface).Name}; scripts implement only their own interfaces for now.");
            }
        }

        if (type.BaseType is { } baseType)
        {
            type.Interfaces.AddRange(baseType.Interfaces.Except(type.Interfaces).ToList());
        }

        // An enum is stored as its underlying primitive, named by its only instance field.
        if (BaseName(definition) == "System.Enum")
        {
            foreach (var fieldHandle in definition.GetFields())
            {
                var field = _md.GetFieldDefinition(fieldHandle);
                if ((field.Attributes & FieldAttributes.Static) == 0)
                {
                    type.EnumUnderlying = Slot(field.DecodeSignature(CilSignatureProvider.Instance, null)) is { IsPrimitive: true } underlying
                        ? underlying
                        : CilSlot.Int32;
                }
            }
        }
    }

    /// <summary>Every type lists all the interfaces it implements, through its interfaces and base classes too.</summary>
    private static void CloseInterfaces(List<CilType> types)
    {
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var type in types)
            {
                var all = type.Interfaces.SelectMany(i => i.Interfaces).Concat(type.BaseType?.Interfaces ?? []).Except(type.Interfaces).ToList();
                changed |= all.Count > 0;
                type.Interfaces.AddRange(all);
            }
        }
    }

    private CilType? GuestType(TypeDefinitionHandle handle)
    {
        if (_types.TryGetValue(handle, out var type))
        {
            return type;
        }

        Problem($"it uses {CilSignatureProvider.TypeName(_md, handle)}, which scripts cannot.");
        return null;
    }

    private void LayOutFields(TypeDefinitionHandle handle)
    {
        var type = _types[handle];
        _where = type.FullName;
        if (type.BaseType is { } baseType)
        {
            type.InstanceFields.AddRange(baseType.InstanceFields);
        }

        foreach (var fieldHandle in _md.GetTypeDefinition(handle).GetFields())
        {
            var definition = _md.GetFieldDefinition(fieldHandle);
            if ((definition.Attributes & FieldAttributes.Literal) != 0 || (type.IsEnum && (definition.Attributes & FieldAttributes.Static) == 0))
            {
                continue; // constants live in the IL that uses them; an enum's value__ is the enum itself
            }

            var slot = Slot(definition.DecodeSignature(CilSignatureProvider.Instance, null)) ?? CilSlot.Object;
            var isStatic = (definition.Attributes & FieldAttributes.Static) != 0;
            var field = new CilField(type, _md.GetString(definition.Name), isStatic, slot)
            {
                Index = isStatic ? type.StaticFields.Count : type.InstanceFields.Count,
            };
            if ((definition.Attributes & FieldAttributes.HasFieldRVA) != 0)
            {
                field.Data = FieldData(definition, slot);
            }

            type.AddField(field);
            _fields[fieldHandle] = field;
        }

        type.Statics = type.StaticFields.Select(f => f.Slot.Default()).ToArray();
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
            CilSlotKind.Struct => _md.GetTypeDefinition(_types.First(t => t.Value == slot.Guest).Key).GetLayout().Size,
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
        switch (sig)
        {
            case UnsupportedSig unsupported:
                Problem($"{unsupported.Display}: {unsupported.Reason}.");
                return null;
            case PrimitiveSig { Code: PrimitiveTypeCode.Void }:
                return null;
            case ArraySig array:
                return Slot(array.Element) is { } element ? Cached(sig.Name, () => CilSlot.ArrayOf(element)) : null;
            case ByRefSig byRef:
                return Slot(byRef.Element) is { } target ? Cached(sig.Name, () => CilSlot.ByRef(target)) : null;
            case GenericSig generic:
                if (_host.HostType(generic.Name) is { } hostGeneric)
                {
                    return Cached(sig.Name, () => CilSlot.HostReference(generic.Name, hostGeneric));
                }

                Problem($"{generic.Name}: generic types are not supported yet.");
                return null;
        }

        if (Primitives.TryGetValue(sig.Name, out var primitive))
        {
            return primitive;
        }

        var named = (NamedSig)sig;
        if (named.Handle.Kind == HandleKind.TypeDefinition)
        {
            var handle = (TypeDefinitionHandle)named.Handle;
            return !_attributes.Contains(handle) && GuestType(handle) is { } guest
                ? Cached(sig.Name, () => CilSlot.GuestType(guest))
                : null;
        }

        if (CilBuiltins.Find(named.FullName) is { } builtinType)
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

    private CilSlot Cached(string name, Func<CilSlot> create)
    {
        if (!_slots.TryGetValue(name, out var slot))
        {
            _slots[name] = slot = create();
        }

        return slot;
    }

    private CilSig Sig(EntityHandle handle) => handle.Kind switch
    {
        HandleKind.TypeDefinition => CilSignatureProvider.Instance.GetTypeFromDefinition(_md, (TypeDefinitionHandle)handle, 0),
        HandleKind.TypeReference => CilSignatureProvider.Instance.GetTypeFromReference(_md, (TypeReferenceHandle)handle, 0),
        HandleKind.TypeSpecification => CilSignatureProvider.Instance.GetTypeFromSpecification(_md, null, (TypeSpecificationHandle)handle, 0),
        _ => new UnsupportedSig("a type", "it is not a type"),
    };
}
