// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;

namespace Borealise.Engine.Scripting.Cil;

internal sealed partial class CilLoader
{
    private void DeclareMethods(CilType type)
    {
        foreach (var handle in _md.GetTypeDefinition(type.Definition).GetMethods())
        {
            var definition = _md.GetMethodDefinition(handle);
            if (definition.GetGenericParameters().Count == 0)
            {
                var method = CreateMethod(type, handle, []);
                if (type.Context.Type.IsEmpty)
                {
                    _methods[handle] = method;
                }
            }
            else if ((definition.Attributes & MethodAttributes.Virtual) != 0)
            {
                _where = $"{type.FullName}::{_md.GetString(definition.Name)}";
                Problem("generic virtual methods are not supported yet.");
            }
            else
            {
                type.GenericMethods.Add(handle); // instantiated when called
            }
        }
    }

    /// <summary>A method of the type (with these method type arguments, for a generic one); its body is read later.</summary>
    private CilMethod CreateMethod(CilType type, MethodDefinitionHandle handle, ImmutableArray<CilSig> arguments)
    {
        var definition = _md.GetMethodDefinition(handle);
        var method = new CilMethod(type, _md.GetString(definition.Name))
        {
            IsStatic = (definition.Attributes & MethodAttributes.Static) != 0,
            IsVirtual = (definition.Attributes & MethodAttributes.Virtual) != 0,
            IsNewSlot = (definition.Attributes & MethodAttributes.NewSlot) != 0,
            IsAbstract = (definition.Attributes & MethodAttributes.Abstract) != 0,
            Definition = handle,
            Context = new CilGenericContext(type.Context.Type, arguments),
            Attributes = AttributeNames(definition.GetCustomAttributes()),
        };
        var (where, context) = (_where, _context);
        (_where, _context) = ($"{type.FullName}::{method.Name}", method.Context);
        if ((definition.Attributes & MethodAttributes.PinvokeImpl) != 0
            || (definition.ImplAttributes & (MethodImplAttributes.InternalCall | MethodImplAttributes.Native | MethodImplAttributes.Unmanaged)) != 0)
        {
            Problem("it calls native code, which scripts cannot.");
        }

        var signature = definition.DecodeSignature(CilSignatureProvider.Instance, method.Context);
        if (signature.Header.CallingConvention != SignatureCallingConvention.Default)
        {
            Problem("variable arguments are not allowed.");
        }

        method.ParameterSlots = signature.ParameterTypes.Select(p => Slot(p) ?? CilSlot.Object).ToArray();
        method.Return = Slot(signature.ReturnType);
        var generic = arguments.IsEmpty ? "" : $"<{string.Join(",", arguments.Select(a => a.Name))}>";
        method.Key = $"{method.Name}{generic}({string.Join(",", signature.ParameterTypes.Select(p => p.Name))})";
        method.OpenKey = OpenKey(method.Name, definition.DecodeSignature(CilSignatureProvider.Instance, null));
        method.Slot = method;
        (_where, _context) = (where, context);
        if (method.Name == ".cctor" && method.IsStatic)
        {
            type.StaticConstructor = method;
        }

        if (arguments.IsEmpty)
        {
            type.MethodList.Add(method); // a generic method's instantiations are found through the type's GenericMethods
        }

        _bodies.Add(method);
        return method;
    }

    private static string OpenKey(string name, MethodSignature<CilSig> signature) =>
        $"{name}{(signature.GenericParameterCount > 0 ? $"``{signature.GenericParameterCount}" : "")}({string.Join(",", signature.ParameterTypes.Select(p => p.Name))})";

    /// <summary>A generic method of the type with these type arguments, made once.</summary>
    private CilMethod? GenericMethod(CilType type, MethodDefinitionHandle handle, ImmutableArray<CilSig> arguments)
    {
        if (_md.GetMethodDefinition(handle).GetGenericParameters().Count != arguments.Length || !TypeArguments(arguments))
        {
            return (CilMethod?)Refuse("it calls a generic method with the wrong number of type arguments.");
        }

        var key = $"{type.FullName}::{MetadataTokensOf(handle)}<{string.Join(",", arguments.Select(a => a.Name))}>";
        if (_genericMethods.TryGetValue(key, out var known))
        {
            return known;
        }

        if (_types.Count + _genericMethods.Count >= MaxInstantiations || key.Length > MaxTypeNameLength)
        {
            return (CilMethod?)Refuse($"its generic types and methods instantiate without end (more than {MaxInstantiations}).");
        }

        return _genericMethods[key] = CreateMethod(type, handle, arguments);
    }

    private static int MetadataTokensOf(MethodDefinitionHandle handle) => System.Reflection.Metadata.Ecma335.MetadataTokens.GetToken(handle);

    /// <summary>
    /// Which method runs for each virtual slot and interface method of the type: what the base class has, then this
    /// type's overrides, its implicit interface implementations and last its explicit ones (<c>void IDoor.Open()</c>).
    /// </summary>
    private void BuildVirtualTable(CilType type)
    {
        if (type.BaseType is { } baseType && Require(baseType, CilTypePhase.Complete))
        {
            foreach (var (slot, implementation) in baseType.VirtualTable)
            {
                type.VirtualTable[slot] = implementation;
            }

            foreach (var (key, implementation) in baseType.HostOverrides)
            {
                type.HostOverrides[key] = implementation;
            }
        }

        foreach (var method in type.MethodList.Where(m => m.IsVirtual && !m.IsStatic))
        {
            if (!method.IsNewSlot && Overridden(type.BaseType, method.Key) is { } overridden)
            {
                method.Slot = overridden.Slot;
            }
            else if (!method.IsNewSlot && !type.IsInterface)
            {
                type.HostOverrides[method.Key] = method; // overrides System.Object's ToString, Equals or GetHashCode
            }

            type.VirtualTable[method.Slot] = method;
        }

        var definition = _md.GetTypeDefinition(type.Definition);
        var declared = definition.GetInterfaceImplementations().Select(i => Slot(Sig(_md.GetInterfaceImplementation(i).Interface))?.Guest).ToHashSet();
        foreach (var @interface in type.Interfaces)
        {
            if (!Require(@interface, CilTypePhase.MethodsDeclared))
            {
                continue;
            }

            foreach (var method in @interface.MethodList.Where(m => m.IsVirtual && !m.IsStatic))
            {
                if (type.VirtualTable.ContainsKey(method) && !declared.Contains(@interface))
                {
                    continue; // the base class implements it already, and this type does not re-implement the interface
                }

                if (Implicit(type, method.Key) is { } implementation)
                {
                    type.VirtualTable[method] = implementation;
                }
                else if (!method.IsAbstract)
                {
                    type.VirtualTable.TryAdd(method, method); // a default interface method
                }
            }
        }

        foreach (var implementationHandle in definition.GetMethodImplementations())
        {
            var implementation = _md.GetMethodImplementation(implementationHandle);
            if (MethodOf(type, implementation.MethodDeclaration) is { } slot
                && implementation.MethodBody.Kind == HandleKind.MethodDefinition
                && type.MethodList.Find(m => m.Definition == (MethodDefinitionHandle)implementation.MethodBody) is { } body)
            {
                if (body.IsStatic || !SameSignature(body, slot))
                {
                    Problem($"{body} implements {slot}, whose signature differs.");
                }

                type.VirtualTable[slot.Slot] = body;
            }
            else
            {
                Problem("it implements a method of a type outside the script, which scripts cannot.");
            }
        }

        if (!type.IsInterface && (definition.Attributes & TypeAttributes.Abstract) == 0)
        {
            foreach (var (slot, implementation) in type.VirtualTable)
            {
                var runs = implementation.IsVirtual && !implementation.DeclaringType.IsInterface
                    ? type.VirtualTable.GetValueOrDefault(implementation.Slot, implementation)
                    : implementation;
                if (runs.IsAbstract)
                {
                    Problem($"{slot} has no implementation.");
                }
            }
        }
    }

    /// <summary>The guest method an explicit implementation names: of a non-generic type, or of an instantiated one.</summary>
    private CilMethod? MethodOf(CilType type, EntityHandle declaration)
    {
        if (declaration.Kind == HandleKind.MethodDefinition)
        {
            var handle = (MethodDefinitionHandle)declaration;
            return _methods.GetValueOrDefault(handle) ?? type.Interfaces.SelectMany(i => i.MethodList).FirstOrDefault(m => m.Definition == handle);
        }

        if (declaration.Kind != HandleKind.MemberReference)
        {
            return null;
        }

        var reference = _md.GetMemberReference((MemberReferenceHandle)declaration);
        return reference.Parent.Kind is HandleKind.TypeSpecification or HandleKind.TypeDefinition or HandleKind.TypeReference
            && Slot(Sig(reference.Parent))?.Guest is { } owner && Require(owner, CilTypePhase.MethodsDeclared)
            ? owner.MethodList.Find(m => m.OpenKey == OpenKey(_md.GetString(reference.Name), reference.DecodeMethodSignature(CilSignatureProvider.Instance, null)))
            : null;
    }

    /// <summary>Whether a call made for one method can run the other: the same parameters and return, slot for slot.</summary>
    private static bool SameSignature(CilMethod a, CilMethod b) =>
        a.Return?.Name == b.Return?.Name && a.ParameterSlots.Select(p => p.Name).SequenceEqual(b.ParameterSlots.Select(p => p.Name));

    private static CilMethod? Overridden(CilType? type, string key)
    {
        for (; type is not null; type = type.BaseType)
        {
            if (type.MethodList.Find(m => m.IsVirtual && !m.IsStatic && m.Key == key) is { } method)
            {
                return method;
            }
        }

        return null;
    }

    private static CilMethod? Implicit(CilType? type, string key)
    {
        for (; type is not null; type = type.BaseType)
        {
            if (type.MethodList.Find(m => !m.IsStatic && m.IsVirtual && m.Key == key) is { } method)
            {
                return method;
            }
        }

        return null;
    }
}
