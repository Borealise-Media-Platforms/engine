// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-06.

using System.Reflection;
using System.Reflection.Metadata;

namespace MNVTEngine.Scripting.Cil;

internal sealed partial class CilLoader
{
    private void DeclareMethods(TypeDefinitionHandle handle)
    {
        var type = _types[handle];
        foreach (var methodHandle in _md.GetTypeDefinition(handle).GetMethods())
        {
            var definition = _md.GetMethodDefinition(methodHandle);
            var method = new CilMethod(type, _md.GetString(definition.Name))
            {
                IsStatic = (definition.Attributes & MethodAttributes.Static) != 0,
                IsVirtual = (definition.Attributes & MethodAttributes.Virtual) != 0,
                IsNewSlot = (definition.Attributes & MethodAttributes.NewSlot) != 0,
                IsAbstract = (definition.Attributes & MethodAttributes.Abstract) != 0,
            };
            _where = method.DeclaringType.FullName + "::" + method.Name;
            if (definition.GetGenericParameters().Count > 0)
            {
                Problem("generic methods are not supported yet.");
            }

            if ((definition.Attributes & MethodAttributes.PinvokeImpl) != 0
                || (definition.ImplAttributes & (MethodImplAttributes.InternalCall | MethodImplAttributes.Native | MethodImplAttributes.Unmanaged)) != 0)
            {
                Problem("it calls native code, which scripts cannot.");
            }

            var signature = definition.DecodeSignature(CilSignatureProvider.Instance, null);
            if (signature.Header.CallingConvention != SignatureCallingConvention.Default)
            {
                Problem("variable arguments are not allowed.");
            }

            method.ParameterSlots = signature.ParameterTypes.Select(p => Slot(p) ?? CilSlot.Object).ToArray();
            method.Return = Slot(signature.ReturnType);
            method.Key = $"{method.Name}({string.Join(",", signature.ParameterTypes.Select(p => p.Name))})";
            method.Slot = method;
            if (method.Name == ".cctor" && method.IsStatic)
            {
                type.StaticConstructor = method;
            }

            type.MethodList.Add(method);
            _methods[methodHandle] = method;
        }
    }

    /// <summary>
    /// Which method runs for each virtual slot and interface method of the type: what the base class has, then this
    /// type's overrides, its implicit interface implementations and last its explicit ones (<c>void IDoor.Open()</c>).
    /// </summary>
    private void BuildVirtualTable(TypeDefinitionHandle handle)
    {
        var type = _types[handle];
        _where = type.FullName;
        if (type.BaseType is { } baseType)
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

        var definition = _md.GetTypeDefinition(handle);
        foreach (var @interface in type.Interfaces)
        {
            foreach (var declared in @interface.MethodList.Where(m => m.IsVirtual && !m.IsStatic))
            {
                if (type.VirtualTable.ContainsKey(declared) && !Declares(definition, @interface))
                {
                    continue; // the base class implements it already, and this type does not re-implement the interface
                }

                if (Implicit(type, declared.Key) is { } implementation)
                {
                    type.VirtualTable[declared] = implementation;
                }
                else if (!declared.IsAbstract)
                {
                    type.VirtualTable.TryAdd(declared, declared); // a default interface method
                }
            }
        }

        foreach (var implementationHandle in definition.GetMethodImplementations())
        {
            var implementation = _md.GetMethodImplementation(implementationHandle);
            if (implementation.MethodDeclaration.Kind == HandleKind.MethodDefinition
                && implementation.MethodBody.Kind == HandleKind.MethodDefinition
                && _methods.TryGetValue((MethodDefinitionHandle)implementation.MethodDeclaration, out var declared)
                && _methods.TryGetValue((MethodDefinitionHandle)implementation.MethodBody, out var body))
            {
                type.VirtualTable[declared.Slot] = body;
            }
            else
            {
                Problem("it implements a method of a type outside the script, which scripts cannot.");
            }
        }

        if ((definition.Attributes & (TypeAttributes.Interface | TypeAttributes.Abstract)) == 0)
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

    private bool Declares(TypeDefinition definition, CilType @interface) => definition.GetInterfaceImplementations()
        .Select(i => _md.GetInterfaceImplementation(i).Interface)
        .Any(i => i.Kind == HandleKind.TypeDefinition && _types.GetValueOrDefault((TypeDefinitionHandle)i) == @interface);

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
