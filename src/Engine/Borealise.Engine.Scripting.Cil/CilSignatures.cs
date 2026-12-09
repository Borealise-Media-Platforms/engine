// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

using System.Collections.Immutable;
using System.Reflection.Metadata;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>A type as a signature names it, before the loader decides whether the guest may use it.</summary>
internal abstract record CilSig
{
    public abstract string Name { get; }
}

internal sealed record PrimitiveSig(PrimitiveTypeCode Code) : CilSig
{
    public override string Name => Code switch
    {
        PrimitiveTypeCode.Boolean => "System.Boolean",
        PrimitiveTypeCode.Char => "System.Char",
        PrimitiveTypeCode.SByte => "System.SByte",
        PrimitiveTypeCode.Byte => "System.Byte",
        PrimitiveTypeCode.Int16 => "System.Int16",
        PrimitiveTypeCode.UInt16 => "System.UInt16",
        PrimitiveTypeCode.Int32 => "System.Int32",
        PrimitiveTypeCode.UInt32 => "System.UInt32",
        PrimitiveTypeCode.Int64 => "System.Int64",
        PrimitiveTypeCode.UInt64 => "System.UInt64",
        PrimitiveTypeCode.Single => "System.Single",
        PrimitiveTypeCode.Double => "System.Double",
        PrimitiveTypeCode.IntPtr => "System.IntPtr",
        PrimitiveTypeCode.UIntPtr => "System.UIntPtr",
        PrimitiveTypeCode.String => "System.String",
        PrimitiveTypeCode.Object => "System.Object",
        PrimitiveTypeCode.Void => "System.Void",
        _ => "System.TypedReference",
    };
}

/// <summary>A type of the guest's (definition) or of another assembly (reference).</summary>
internal sealed record NamedSig(string FullName, EntityHandle Handle) : CilSig
{
    public override string Name => FullName;
}

internal sealed record ArraySig(CilSig Element) : CilSig
{
    public override string Name { get; } = Element.Name + "[]";
}

internal sealed record ByRefSig(CilSig Element) : CilSig
{
    public override string Name { get; } = Element.Name + "&";
}

/// <summary>An instantiated generic type (<c>System.Collections.Generic.List`1&lt;System.Int32&gt;</c>).</summary>
internal sealed record GenericSig(CilSig Definition, ImmutableArray<CilSig> Arguments) : CilSig
{
    public override string Name { get; } = $"{Definition.Name}<{string.Join(",", Arguments.Select(a => a.Name))}>";
}

/// <summary>A generic parameter left open: <c>!0</c> of the declaring type, <c>!!0</c> of the method.</summary>
internal sealed record GenericParameterSig(int Index, bool OfMethod) : CilSig
{
    public override string Name => OfMethod ? $"!!{Index}" : $"!{Index}";
}

/// <summary>The type arguments signatures are decoded with: generic parameters become them.</summary>
internal sealed record CilGenericContext(ImmutableArray<CilSig> Type, ImmutableArray<CilSig> Method)
{
    public static CilGenericContext Empty { get; } = new([], []);
}

/// <summary>Something the sandbox cannot run (yet), with why.</summary>
internal sealed record UnsupportedSig(string Display, string Reason) : CilSig
{
    public override string Name => Display;
}

/// <summary>Decodes signatures into <see cref="CilSig"/>; modifiers (<c>in</c>, <c>volatile</c>) are dropped.</summary>
internal sealed class CilSignatureProvider : ISignatureTypeProvider<CilSig, object?>
{
    /// <summary>Deeper nesting (of type names, of type specifications) is refused: a crafted assembly can make it a cycle.</summary>
    private const int MaxDepth = 32;

    [ThreadStatic]
    private static int t_specificationDepth;

    public static CilSignatureProvider Instance { get; } = new();

    public CilSig GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode == PrimitiveTypeCode.TypedReference
        ? new UnsupportedSig("System.TypedReference", "typed references are not allowed")
        : new PrimitiveSig(typeCode);

    public CilSig GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) =>
        new NamedSig(TypeName(reader, handle), handle);

    public CilSig GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) =>
        new NamedSig(TypeName(reader, handle), handle);

    public CilSig GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
    {
        if (++t_specificationDepth > MaxDepth)
        {
            t_specificationDepth = 0;
            throw new BadImageFormatException("Type specifications nest too deeply.");
        }

        try
        {
            return reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
        }
        finally
        {
            t_specificationDepth = Math.Max(0, t_specificationDepth - 1);
        }
    }

    public CilSig GetSZArrayType(CilSig elementType) => elementType is UnsupportedSig ? elementType : new ArraySig(elementType);

    public CilSig GetArrayType(CilSig elementType, ArrayShape shape) =>
        new UnsupportedSig(elementType.Name + "[,]", "multi-dimensional arrays are not supported yet");

    public CilSig GetByReferenceType(CilSig elementType) => new ByRefSig(elementType);

    public CilSig GetPointerType(CilSig elementType) => new UnsupportedSig(elementType.Name + "*", "pointers (unsafe code) are not allowed");

    public CilSig GetFunctionPointerType(MethodSignature<CilSig> signature) =>
        new UnsupportedSig("delegate*", "function pointers are not allowed");

    public CilSig GetGenericInstantiation(CilSig genericType, ImmutableArray<CilSig> typeArguments) =>
        genericType is UnsupportedSig ? genericType : typeArguments.FirstOrDefault(a => a is UnsupportedSig) ?? new GenericSig(genericType, typeArguments);

    /// <summary>Without a context (a member reference's own signature) parameters stay open, which is how members are matched.</summary>
    public CilSig GetGenericMethodParameter(object? genericContext, int index) =>
        genericContext is CilGenericContext context && (uint)index < (uint)context.Method.Length ? context.Method[index] : new GenericParameterSig(index, OfMethod: true);

    public CilSig GetGenericTypeParameter(object? genericContext, int index) =>
        genericContext is CilGenericContext context && (uint)index < (uint)context.Type.Length ? context.Type[index] : new GenericParameterSig(index, OfMethod: false);

    public CilSig GetModifiedType(CilSig modifier, CilSig unmodifiedType, bool isRequired) => unmodifiedType;

    public CilSig GetPinnedType(CilSig elementType) => new UnsupportedSig(elementType.Name, "pinning (fixed) is not allowed");

    public static string TypeName(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var name = "";
        for (var depth = 0; depth < MaxDepth; depth++)
        {
            var type = reader.GetTypeDefinition(handle);
            name = name.Length == 0 ? reader.GetString(type.Name) : reader.GetString(type.Name) + "+" + name;
            if (type.GetDeclaringType() is not { IsNil: false } outer)
            {
                var space = reader.GetString(type.Namespace);
                return space.Length == 0 ? name : space + "." + name;
            }

            handle = outer;
        }

        throw new BadImageFormatException("Nested types nest too deeply.");
    }

    public static string TypeName(MetadataReader reader, TypeReferenceHandle handle)
    {
        var name = "";
        for (var depth = 0; depth < MaxDepth; depth++)
        {
            var type = reader.GetTypeReference(handle);
            name = name.Length == 0 ? reader.GetString(type.Name) : reader.GetString(type.Name) + "+" + name;
            if (type.ResolutionScope.IsNil || type.ResolutionScope.Kind != HandleKind.TypeReference)
            {
                var space = reader.GetString(type.Namespace);
                return space.Length == 0 ? name : space + "." + name;
            }

            handle = (TypeReferenceHandle)type.ResolutionScope;
        }

        throw new BadImageFormatException("Nested types nest too deeply.");
    }
}
