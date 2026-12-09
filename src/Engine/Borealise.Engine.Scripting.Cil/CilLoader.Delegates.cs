// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

using System.Reflection.Metadata;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// Delegate types, the guest's own (<c>delegate void Hit(int damage)</c>) and those the host names (<c>Action</c>,
/// <c>Func</c>): their delegates are <see cref="CilCallback"/> objects, made by their constructor and run by their
/// <c>Invoke</c>, both implemented by the interpreter. Nothing else of a delegate type is callable.
/// </summary>
internal sealed partial class CilLoader
{
    private static readonly CilBinding Create = new(".ctor", CilExecution.CreateDelegate, IsField: false);
    private static readonly CilBinding Run = new("Invoke", CilExecution.InvokeDelegate, IsField: false);

    private readonly Dictionary<TypeDefinitionHandle, (string Name, int Arity)> _delegates = [];

    private void DeclareDelegate(TypeDefinitionHandle handle, string name)
    {
        foreach (var methodHandle in _md.GetTypeDefinition(handle).GetMethods())
        {
            var method = _md.GetMethodDefinition(methodHandle);
            if (_md.GetString(method.Name) == "Invoke")
            {
                _delegates[handle] = (name, method.DecodeSignature(CilSignatureProvider.Instance, null).ParameterTypes.Length);
                return;
            }
        }

        Problem("the delegate has no Invoke method.");
    }

    /// <summary>How many parameters delegates of the type take; null when it is not a delegate type.</summary>
    private int? DelegateArity(CilSig type)
    {
        var definition = type is GenericSig generic ? generic.Definition : type;
        return definition is NamedSig { Handle.Kind: HandleKind.TypeDefinition } named
            ? _delegates.TryGetValue((TypeDefinitionHandle)named.Handle, out var guest) ? guest.Arity : null
            : _host.DelegateArity(definition.Name);
    }

    private object? DelegateMember(CilSig type, int arity, string name, MethodSignature<CilSig> signature, System.Reflection.Metadata.ILOpCode op)
    {
        if (Slot(type) is not { } slot)
        {
            return null;
        }

        var parameters = signature.ParameterTypes.Length;
        if (name == ".ctor" && parameters == 2 && op == System.Reflection.Metadata.ILOpCode.Newobj)
        {
            return new CilHostCall(Create, ".ctor(System.Object,System.IntPtr)", 3, HasThis: true, Returns: true, type.Name) { Type = slot, DelegateArity = arity };
        }

        if (name == "Invoke" && parameters == arity)
        {
            var returns = signature.ReturnType is not PrimitiveSig { Code: PrimitiveTypeCode.Void };
            return new CilHostCall(Run, OpenKey(name, signature), parameters + 1, HasThis: true, returns, type.Name) { Type = slot };
        }

        return Refuse($"it calls {type.Name}::{name}; scripts only make and invoke delegates.");
    }
}
