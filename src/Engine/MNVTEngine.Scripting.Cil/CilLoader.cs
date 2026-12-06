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
/// Generic types and methods are instantiated here, once per set of type arguments the guest uses, so the interpreter
/// only ever sees closed types.
/// </summary>
internal sealed partial class CilLoader
{
    /// <summary>Deeper inheritance is refused; a crafted assembly could also make a class its own base.</summary>
    private const int MaxInheritanceDepth = 64;

    /// <summary>Generic types and methods instantiated, at most; generic code can ask for new ones without end.</summary>
    private const int MaxInstantiations = 1024;

    /// <summary>IL read in all, instantiations included, at most: loading must stay cheap even when it fails.</summary>
    private const int MaxLoadedCode = 4 << 20;

    private const int MaxTypeNameLength = 1024;

    private readonly PEReader _pe;
    private readonly MetadataReader _md;
    private readonly CilHost _host;
    private readonly List<string> _problems = [];
    private readonly Dictionary<TypeDefinitionHandle, string> _definitions = [];
    private readonly Dictionary<string, CilType> _types = new(StringComparer.Ordinal);
    private readonly List<CilType> _order = [];
    private readonly List<CilMethod> _bodies = [];
    private readonly Dictionary<FieldDefinitionHandle, CilField> _fields = [];
    private readonly Dictionary<MethodDefinitionHandle, CilMethod> _methods = [];
    private readonly Dictionary<string, CilMethod> _genericMethods = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CilSlot> _slots = new(StringComparer.Ordinal);
    private readonly HashSet<TypeDefinitionHandle> _attributes = [];
    private CilGenericContext _context = CilGenericContext.Empty;
    private string _where = "";
    private long _loadedCode;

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
        CilBlobs.Check(_md);
        foreach (var handle in _md.TypeDefinitions)
        {
            DeclareType(handle);
        }

        foreach (var handle in _definitions.Keys.ToList())
        {
            if (_md.GetTypeDefinition(handle).GetGenericParameters().Count == 0)
            {
                Instance(handle, []);
            }
        }

        // Building a type or reading a body can instantiate more generic types and methods: go until none are new.
        for (int types = 0, bodies = 0; types < _order.Count || bodies < _bodies.Count;)
        {
            if (_loadedCode > MaxLoadedCode)
            {
                Problem($"it has more than {MaxLoadedCode} bytes of IL with its generic instantiations.");
                return [];
            }

            if (types < _order.Count)
            {
                Require(_order[types++], CilTypePhase.Complete);
            }
            else
            {
                var method = _bodies[bodies++];
                (_where, _context) = (method.ToString(), method.Context);
                DecodeBody(method);
            }
        }

        foreach (var type in _order)
        {
            CheckNesting(type, []);
        }

        if (_problems.Count > 0)
        {
            return []; // a struct that holds itself would recurse forever when created
        }

        foreach (var type in _order)
        {
            type.Statics = type.StaticFields.Select(f => f.Slot.Default()).ToArray();
        }

        return _order;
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

        if (baseName == "System.MulticastDelegate")
        {
            Problem("delegates (lambdas, events) are not supported yet.");
        }
        else if (Depth(handle) > MaxInheritanceDepth)
        {
            Problem($"its base classes go deeper than {MaxInheritanceDepth} or form a cycle.");
        }
        else if (_definitions.ContainsValue(name))
        {
            Problem("the assembly defines this type twice.");
        }
        else
        {
            _definitions[handle] = name;
        }
    }

    private string? BaseName(TypeDefinition type) => type.BaseType.IsNil ? null : type.BaseType.Kind switch
    {
        HandleKind.TypeReference => CilSignatureProvider.TypeName(_md, (TypeReferenceHandle)type.BaseType),
        HandleKind.TypeDefinition => CilSignatureProvider.TypeName(_md, (TypeDefinitionHandle)type.BaseType),
        _ => null,
    };

    /// <summary>How many guest base classes the definition has (through generic ones too), counted up to past the limit.</summary>
    private int Depth(TypeDefinitionHandle handle)
    {
        var depth = 0;
        for (var type = _md.GetTypeDefinition(handle); depth <= MaxInheritanceDepth; depth++)
        {
            var baseType = type.BaseType;
            if (!baseType.IsNil && baseType.Kind == HandleKind.TypeSpecification
                && Sig(baseType) is GenericSig { Definition: NamedSig { Handle.Kind: HandleKind.TypeDefinition } generic })
            {
                baseType = generic.Handle;
            }

            if (baseType.IsNil || baseType.Kind != HandleKind.TypeDefinition)
            {
                break;
            }

            type = _md.GetTypeDefinition((TypeDefinitionHandle)baseType);
        }

        return depth;
    }

    /// <summary>The guest type for a definition and type arguments, created on first use (and built later, in phases).</summary>
    private CilType? Instance(TypeDefinitionHandle handle, ImmutableArray<CilSig> arguments)
    {
        if (!_definitions.TryGetValue(handle, out var name))
        {
            Problem($"it uses {CilSignatureProvider.TypeName(_md, handle)}, which scripts cannot.");
            return null;
        }

        var definition = _md.GetTypeDefinition(handle);
        var arity = definition.GetGenericParameters().Count;
        if (arguments.Length != arity)
        {
            Problem($"it uses {name} with {arguments.Length} type arguments; it takes {arity}.");
            return null;
        }

        var fullName = arity == 0 ? name : $"{name}<{string.Join(",", arguments.Select(a => a.Name))}>";
        if (_types.TryGetValue(fullName, out var known))
        {
            return known;
        }

        if (_types.Count + _genericMethods.Count >= MaxInstantiations || fullName.Length > MaxTypeNameLength)
        {
            Problem($"its generic types and methods instantiate without end (more than {MaxInstantiations}, or names past {MaxTypeNameLength} characters).");
            return null;
        }

        if (!TypeArguments(arguments))
        {
            return null;
        }

        var baseName = BaseName(definition);
        var type = new CilType(fullName, baseName is "System.ValueType" or "System.Enum", (definition.Attributes & TypeAttributes.Interface) != 0)
        {
            Definition = handle,
            Context = new CilGenericContext(arguments, []),
        };
        if (baseName == "System.Enum")
        {
            type.EnumUnderlying = Underlying(definition);
        }

        _types[fullName] = type;
        _order.Add(type);
        return type;
    }

    /// <summary>Type arguments must be types a location can hold (not void, not a ref).</summary>
    private bool TypeArguments(ImmutableArray<CilSig> arguments)
    {
        foreach (var argument in arguments)
        {
            if (Slot(argument) is not { Kind: not CilSlotKind.Address })
            {
                Problem($"{argument.Name} cannot be a type argument.");
                return false;
            }
        }

        return true;
    }

    /// <summary>An enum is stored as its underlying primitive, named by its only instance field.</summary>
    private CilSlot Underlying(TypeDefinition definition)
    {
        foreach (var fieldHandle in definition.GetFields())
        {
            var field = _md.GetFieldDefinition(fieldHandle);
            if ((field.Attributes & FieldAttributes.Static) == 0
                && field.DecodeSignature(CilSignatureProvider.Instance, null) is PrimitiveSig primitive
                && Primitives.TryGetValue(primitive.Name, out var slot) && slot.IsPrimitive)
            {
                return slot;
            }
        }

        return CilSlot.Int32;
    }

    /// <summary>Builds the type up to the phase (and what it depends on up to theirs); false on a cycle.</summary>
    private bool Require(CilType? type, CilTypePhase phase)
    {
        if (type is null || type.Definition.IsNil)
        {
            return type is not null; // the built-in types come complete
        }

        while (type.Phase < phase)
        {
            if (type.Building)
            {
                Problem($"{type.FullName} depends on itself (a cycle of base types or interfaces).");
                return false;
            }

            var (where, context) = (_where, _context);
            (type.Building, _where, _context) = (true, type.FullName, type.Context);
            try
            {
                switch (type.Phase)
                {
                    case CilTypePhase.Created: LinkType(type); break;
                    case CilTypePhase.Linked: LayOutFields(type); break;
                    case CilTypePhase.LaidOut: DeclareMethods(type); break;
                    default: BuildVirtualTable(type); break;
                }
            }
            finally
            {
                (type.Building, _where, _context) = (false, where, context);
            }

            type.Phase++;
        }

        return true;
    }
}
