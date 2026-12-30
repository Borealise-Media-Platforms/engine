// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Borealise.Engine.Scripting.Cil;

internal sealed partial class CilLoader
{
    private const int MaxCodeSize = 1 << 20;
    private const int MaxLocalsOrStack = 4096;

    private readonly Dictionary<int, string> _strings = [];

    private void DecodeBody(CilMethod method)
    {
        var definition = _md.GetMethodDefinition(method.Definition);
        if (definition.RelativeVirtualAddress == 0)
        {
            if (!method.IsAbstract)
            {
                Problem("it has no body.");
            }

            return;
        }

        var body = _pe.GetMethodBody(definition.RelativeVirtualAddress);

        if (body.Size > MaxCodeSize || body.MaxStack > MaxLocalsOrStack)
        {
            Problem("it is too large.");
            return;
        }

        _loadedCode += body.Size;
        method.MaxStack = body.MaxStack;
        if (!body.LocalSignature.IsNil)
        {
            var locals = _md.GetStandaloneSignature(body.LocalSignature).DecodeLocalSignature(CilSignatureProvider.Instance, _context);
            method.Locals = locals.Length <= MaxLocalsOrStack ? locals.Select(l => Slot(l) ?? CilSlot.Object).ToArray() : [];
        }

        var reader = body.GetILReader();
        var offsets = new Dictionary<int, int>();
        var code = new List<CilInstruction>();
        var branches = new List<(int Index, int[] Targets)>();
        while (reader.RemainingBytes > 0)
        {
            offsets[reader.Offset] = code.Count;
            if (Decode(ref reader, method, out var targets) is not { } instruction)
            {
                return; // the problem is recorded; the rest of the body would only repeat it
            }

            if (targets is not null)
            {
                branches.Add((code.Count, targets));
            }

            code.Add(instruction);
        }

        var ilSize = reader.Offset;

        foreach (var (index, targets) in branches)
        {
            var indexes = new int[targets.Length];
            for (var i = 0; i < targets.Length; i++)
            {
                if (!offsets.TryGetValue(targets[i], out indexes[i]))
                {
                    Problem("a branch lands inside an instruction or outside the method.");
                    return;
                }
            }

            var old = code[index];
            code[index] = old.Code == ILOpCode.Switch
                ? new CilInstruction(old.Code, 0, indexes)
                : new CilInstruction(old.Code, indexes[0], old.Operand);
        }

        method.Code = [.. code];
        if (code.Count == 0)
        {
            Problem("its body is empty.");
            return;
        }

        offsets[ilSize] = code.Count; // a block may end at the end of the method
        var regions = new List<CilRegion>();
        foreach (var region in body.ExceptionRegions)
        {
            if (!offsets.TryGetValue(region.TryOffset, out var tryStart) || !offsets.TryGetValue(region.TryOffset + region.TryLength, out var tryEnd)
                || !offsets.TryGetValue(region.HandlerOffset, out var handlerStart) || !offsets.TryGetValue(region.HandlerOffset + region.HandlerLength, out var handlerEnd)
                || tryStart >= tryEnd || handlerStart >= handlerEnd || handlerStart >= code.Count
                || (handlerStart < tryEnd && tryStart < handlerEnd) // a handler inside its own try would run itself without end
                || (region.Kind == ExceptionRegionKind.Filter && offsets.TryGetValue(region.FilterOffset, out var filter) && filter >= tryStart && filter < tryEnd)
                || (region.Kind == ExceptionRegionKind.Filter && (!offsets.TryGetValue(region.FilterOffset, out _) || offsets[region.FilterOffset] >= code.Count)))
            {
                Problem("a try block or handler does not line up with its instructions.");
                return;
            }

            var catchType = region.Kind == ExceptionRegionKind.Catch ? Slot(Sig(region.CatchType)) : null;
            if (region.Kind == ExceptionRegionKind.Catch && catchType is null)
            {
                return;
            }

            regions.Add(new CilRegion(region.Kind, tryStart, tryEnd, handlerStart, handlerEnd,
                region.Kind == ExceptionRegionKind.Filter ? offsets[region.FilterOffset] : -1, catchType));
        }

        method.Regions = [.. regions];

        VerifyStack(method);
    }

    /// <summary>One instruction, folded into its general form, with its token resolved; null when the guest may not use it.</summary>
    private CilInstruction? Decode(ref BlobReader reader, CilMethod method, out int[]? targets)
    {
        targets = null;
        var first = reader.ReadByte();
        var op = first == 0xFE ? (ILOpCode)(0xFE00 | reader.ReadByte()) : (ILOpCode)first;
        switch (op)
        {
            case >= ILOpCode.Ldarg_0 and <= ILOpCode.Ldarg_3: return Argument(ILOpCode.Ldarg, (int)op - (int)ILOpCode.Ldarg_0, method);
            case >= ILOpCode.Ldloc_0 and <= ILOpCode.Ldloc_3: return Local(ILOpCode.Ldloc, (int)op - (int)ILOpCode.Ldloc_0, method);
            case >= ILOpCode.Stloc_0 and <= ILOpCode.Stloc_3: return Local(ILOpCode.Stloc, (int)op - (int)ILOpCode.Stloc_0, method);
            case ILOpCode.Ldarg_s: return Argument(ILOpCode.Ldarg, reader.ReadByte(), method);
            case ILOpCode.Ldarga_s: return Argument(ILOpCode.Ldarga, reader.ReadByte(), method);
            case ILOpCode.Starg_s: return Argument(ILOpCode.Starg, reader.ReadByte(), method);
            case ILOpCode.Ldloc_s: return Local(ILOpCode.Ldloc, reader.ReadByte(), method);
            case ILOpCode.Ldloca_s: return Local(ILOpCode.Ldloca, reader.ReadByte(), method);
            case ILOpCode.Stloc_s: return Local(ILOpCode.Stloc, reader.ReadByte(), method);
            case ILOpCode.Ldarg or ILOpCode.Ldarga or ILOpCode.Starg: return Argument(op, reader.ReadUInt16(), method);
            case ILOpCode.Ldloc or ILOpCode.Ldloca or ILOpCode.Stloc: return Local(op, reader.ReadUInt16(), method);
            case >= ILOpCode.Ldc_i4_m1 and <= ILOpCode.Ldc_i4_8: return new CilInstruction(ILOpCode.Ldc_i4, (int)op - (int)ILOpCode.Ldc_i4_0, null); // ldc.i4.m1 is -1: ILOpCode is unsigned
            case ILOpCode.Ldc_i4_s: return new CilInstruction(ILOpCode.Ldc_i4, reader.ReadSByte(), null);
            case ILOpCode.Ldc_i4: return new CilInstruction(op, reader.ReadInt32(), null);
            case ILOpCode.Ldc_i8: return new CilInstruction(op, reader.ReadInt64(), null);
            case ILOpCode.Ldc_r4: return new CilInstruction(op, BitConverter.DoubleToInt64Bits(reader.ReadSingle()), null);
            case ILOpCode.Ldc_r8: return new CilInstruction(op, BitConverter.DoubleToInt64Bits(reader.ReadDouble()), null);
            case ILOpCode.Switch:
                var count = reader.ReadUInt32();
                if (count > MaxCodeSize / 4)
                {
                    Problem("a switch is too large.");
                    return null;
                }

                var raw = new int[count];
                for (var i = 0; i < raw.Length; i++)
                {
                    raw[i] = reader.ReadInt32();
                }

                var origin = reader.Offset;
                targets = raw.Select(t => origin + t).ToArray();
                return new CilInstruction(op, 0, null);
            case ILOpCode.Ldstr:
                var token = reader.ReadInt32();
                if (!_strings.TryGetValue(token, out var text))
                {
                    _strings[token] = text = _md.GetUserString(MetadataTokens.UserStringHandle(token)); // one instance per literal, as interning gives
                }

                return new CilInstruction(op, 0, text);
            case ILOpCode.Unaligned:
                reader.ReadByte();
                return new CilInstruction(ILOpCode.Nop, 0, null);
            case ILOpCode.Volatile or ILOpCode.Tail or ILOpCode.Readonly:
                return new CilInstruction(ILOpCode.Nop, 0, null);
        }

        if (op.IsBranch())
        {
            var offset = op.GetBranchOperandSize() == 1 ? reader.ReadSByte() : reader.ReadInt32();
            targets = [reader.Offset + offset];
            return new CilInstruction(Long(op), 0, null);
        }

        if (TokenKind(op) is { } kind)
        {
            var token = MetadataTokens.EntityHandle(reader.ReadInt32());
            return Resolve(op, kind, token) is var operand && operand is not null ? new CilInstruction(op, 0, operand) : null;
        }

        if (Supported(op))
        {
            return new CilInstruction(op, 0, null);
        }

        Problem($"it uses the {op.ToString().ToLowerInvariant().Replace('_', '.')} instruction, which scripts cannot.");
        return null;
    }

    private CilInstruction? Argument(ILOpCode op, int index, CilMethod method)
    {
        if (index < method.ArgumentCount)
        {
            return new CilInstruction(op, index, ArgumentSlot(method, index));
        }

        Problem($"it uses argument {index}, which does not exist.");
        return null;
    }

    internal static CilSlot ArgumentSlot(CilMethod method, int index) => method.IsStatic
        ? method.ParameterSlots[index]
        : index == 0
            ? method.DeclaringType.IsValueType ? CilSlot.ByRef(CilSlot.GuestType(method.DeclaringType)) : CilSlot.GuestType(method.DeclaringType)
            : method.ParameterSlots[index - 1];

    private CilInstruction? Local(ILOpCode op, int index, CilMethod method)
    {
        if (index < method.Locals.Length)
        {
            return new CilInstruction(op, index, method.Locals[index]);
        }

        Problem($"it uses local {index}, which does not exist.");
        return null;
    }

    private static ILOpCode Long(ILOpCode op) => op switch
    {
        ILOpCode.Br_s => ILOpCode.Br,
        ILOpCode.Brfalse_s => ILOpCode.Brfalse,
        ILOpCode.Brtrue_s => ILOpCode.Brtrue,
        ILOpCode.Beq_s => ILOpCode.Beq,
        ILOpCode.Bge_s => ILOpCode.Bge,
        ILOpCode.Bgt_s => ILOpCode.Bgt,
        ILOpCode.Ble_s => ILOpCode.Ble,
        ILOpCode.Blt_s => ILOpCode.Blt,
        ILOpCode.Bne_un_s => ILOpCode.Bne_un,
        ILOpCode.Bge_un_s => ILOpCode.Bge_un,
        ILOpCode.Bgt_un_s => ILOpCode.Bgt_un,
        ILOpCode.Ble_un_s => ILOpCode.Ble_un,
        ILOpCode.Blt_un_s => ILOpCode.Blt_un,
        ILOpCode.Leave_s => ILOpCode.Leave,
        _ => op,
    };

    private enum Token
    {
        Method,
        Field,
        Type,
        Ldtoken,
    }

    private static Token? TokenKind(ILOpCode op) => op switch
    {
        ILOpCode.Call or ILOpCode.Callvirt or ILOpCode.Newobj or ILOpCode.Jmp or ILOpCode.Ldftn or ILOpCode.Ldvirtftn => Token.Method,
        ILOpCode.Ldfld or ILOpCode.Ldflda or ILOpCode.Stfld or ILOpCode.Ldsfld or ILOpCode.Ldsflda or ILOpCode.Stsfld => Token.Field,
        ILOpCode.Ldtoken => Token.Ldtoken,
        ILOpCode.Box or ILOpCode.Unbox or ILOpCode.Unbox_any or ILOpCode.Castclass or ILOpCode.Isinst or ILOpCode.Newarr
            or ILOpCode.Ldelema or ILOpCode.Ldelem or ILOpCode.Stelem or ILOpCode.Ldobj or ILOpCode.Stobj or ILOpCode.Cpobj
            or ILOpCode.Initobj or ILOpCode.Constrained or ILOpCode.Sizeof or ILOpCode.Mkrefany or ILOpCode.Refanyval or ILOpCode.Calli => Token.Type,
        _ => null,
    };

    private object? Resolve(ILOpCode op, Token kind, EntityHandle token)
    {
        switch (op)
        {
            case ILOpCode.Jmp or ILOpCode.Calli or ILOpCode.Mkrefany or ILOpCode.Refanyval or ILOpCode.Sizeof:
                Problem($"it uses the {op.ToString().ToLowerInvariant()} instruction, which scripts cannot.");
                return null;
        }

        return kind switch
        {
            Token.Method => ResolveMethod(op, token),
            Token.Field => ResolveField(op, token),
            Token.Ldtoken => token.Kind == HandleKind.FieldDefinition && _fields.TryGetValue((FieldDefinitionHandle)token, out var field) && field.Data is not null
                ? field
                : Refuse("reflection (typeof, ldtoken) is not allowed."),
            _ => Slot(Sig(token)),
        };
    }

    private object? Refuse(string what)
    {
        Problem(what);
        return null;
    }

    private object? ResolveMethod(ILOpCode op, EntityHandle token)
    {
        var arguments = ImmutableArray<CilSig>.Empty;
        if (token.Kind == HandleKind.MethodSpecification)
        {
            var specification = _md.GetMethodSpecification((MethodSpecificationHandle)token);
            arguments = specification.DecodeSignature(CilSignatureProvider.Instance, _context);
            if (arguments.IsEmpty || !TypeArguments(arguments))
            {
                return Refuse("it calls a generic method without usable type arguments.");
            }

            token = specification.Method;
        }

        if (token.Kind == HandleKind.MethodDefinition)
        {
            var handle = (MethodDefinitionHandle)token;
            var owner = _md.GetMethodDefinition(handle).GetDeclaringType();
            if (_delegates.TryGetValue(owner, out var guestDelegate) && arguments.IsEmpty)
            {
                var definition = _md.GetMethodDefinition(handle);
                return DelegateMember(Sig(owner), guestDelegate.Arity, _md.GetString(definition.Name), definition.DecodeSignature(CilSignatureProvider.Instance, null), op);
            }

            if (!arguments.IsEmpty && _md.GetTypeDefinition(owner).GetGenericParameters().Count == 0
                && Instance(owner, []) is { } type && Require(type, CilTypePhase.MethodsDeclared) && type.GenericMethods.Contains(handle))
            {
                return GenericMethod(type, handle, arguments);
            }

            return arguments.IsEmpty && _methods.TryGetValue(handle, out var method)
                ? method
                : Refuse($"it calls {CilSignatureProvider.TypeName(_md, owner)}::{_md.GetString(_md.GetMethodDefinition(handle).Name)}, which scripts cannot.");
        }

        if (token.Kind != HandleKind.MemberReference)
        {
            return Refuse("it calls something that is not a method.");
        }

        var reference = _md.GetMemberReference((MemberReferenceHandle)token);
        if (reference.Parent.Kind is not (HandleKind.TypeReference or HandleKind.TypeSpecification))
        {
            return Refuse($"it calls {Describe(token)}, which scripts cannot.");
        }

        var signature = reference.DecodeMethodSignature(CilSignatureProvider.Instance, null);
        var name = _md.GetString(reference.Name);
        var parent = Sig(reference.Parent);
        if (DelegateArity(parent) is { } arity)
        {
            return arguments.IsEmpty ? DelegateMember(parent, arity, name, signature, op) : Refuse("it calls a generic method of a delegate.");
        }

        if (parent is GenericSig { Definition: NamedSig { Handle.Kind: HandleKind.TypeDefinition } })
        {
            return GuestMember(parent, OpenKey(name, signature), arguments);
        }

        if (signature.GenericParameterCount != arguments.Length)
        {
            return Refuse($"it calls {parent.Name}::{name} with the wrong number of type arguments.");
        }

        var key = OpenKey(name, signature);
        var declaring = parent.Name;
        if (parent is GenericSig builtinParent && BuiltinGeneric(builtinParent) is { } builtinGeneric)
        {
            return builtinGeneric.MethodList.Find(m => m.OpenKey == key) ?? Refuse($"it calls {declaring}::{key}, which scripts cannot.");
        }

        if (CilBuiltins.Find(declaring) is { } builtin)
        {
            for (var type = builtin; type is not null; type = type.BaseType)
            {
                if (type.MethodList.Find(m => m.Key == key) is { } method)
                {
                    return method;
                }
            }

            return Refuse($"it calls {declaring}::{key}, which scripts cannot.");
        }

        if (_host.HostBaseClass(declaring)?.MethodList.Find(m => m.Key == key) is { } hostEvent)
        {
            return hostEvent; // a host base class's virtual event; its other members are bindings
        }

        var hostType = parent is GenericSig generic ? GenericSlot(generic) : null;
        if (parent is GenericSig && hostType is null)
        {
            return null;
        }

        var binding = _host.Binding($"{declaring}::{key}") ?? (parent is GenericSig open ? _host.Binding($"{open.Definition.Name}::{key}") : null);
        if (binding is null || binding.IsField)
        {
            return Refuse($"it calls {declaring}::{key}, which scripts cannot.");
        }

        var returns = !(signature.ReturnType is PrimitiveSig { Code: PrimitiveTypeCode.Void });
        var hasThis = signature.Header.IsInstance;
        return new CilHostCall(binding, key, signature.ParameterTypes.Length + (hasThis ? 1 : 0), hasThis, returns || op == ILOpCode.Newobj, declaring)
        {
            Type = hostType,
            MethodArguments = arguments.Select(a => Slot(a)!).ToArray(),
            Tuple = arguments.IsEmpty ? null : ReturnedTuple(signature.ReturnType, arguments),
        };
    }

    /// <summary>A method of an instantiated guest generic type, matched by name and open signature.</summary>
    private object? GuestMember(CilSig parent, string openKey, ImmutableArray<CilSig> arguments)
    {
        if (Slot(parent)?.Guest is not { } type || !Require(type, CilTypePhase.MethodsDeclared))
        {
            return null;
        }

        if (arguments.IsEmpty)
        {
            return type.MethodList.Find(m => m.OpenKey == openKey) ?? Refuse($"it calls {type.FullName}::{openKey}, which does not exist.");
        }

        foreach (var handle in type.GenericMethods)
        {
            if (OpenKey(_md.GetString(_md.GetMethodDefinition(handle).Name), _md.GetMethodDefinition(handle).DecodeSignature(CilSignatureProvider.Instance, null)) == openKey)
            {
                return GenericMethod(type, handle, arguments);
            }
        }

        return Refuse($"it calls {type.FullName}::{openKey}, which does not exist.");
    }

    private object? ResolveField(ILOpCode op, EntityHandle token)
    {
        var wantsStatic = op is ILOpCode.Ldsfld or ILOpCode.Ldsflda or ILOpCode.Stsfld;
        if (token.Kind == HandleKind.FieldDefinition && _fields.TryGetValue((FieldDefinitionHandle)token, out var field))
        {
            return field.IsStatic == wantsStatic ? field : Refuse($"it uses {field} as a{(wantsStatic ? " static" : "n instance")} field.");
        }

        if (token.Kind == HandleKind.MemberReference
            && _md.GetMemberReference((MemberReferenceHandle)token) is { Parent.Kind: HandleKind.TypeSpecification } member
            && Sig(member.Parent) is GenericSig { Definition: NamedSig { Handle.Kind: HandleKind.TypeDefinition } } parent)
        {
            var name = _md.GetString(member.Name);
            return Slot(parent)?.Guest is { } type && Require(type, CilTypePhase.LaidOut)
                && type.InstanceFields.Concat(type.StaticFields).FirstOrDefault(f => f.DeclaringType == type && f.Name == name) is { } generic
                ? generic.IsStatic == wantsStatic ? generic : Refuse($"it uses {generic} as a{(wantsStatic ? " static" : "n instance")} field.")
                : Refuse($"it uses the field {parent.Name}::{name}, which does not exist.");
        }

        if (token.Kind == HandleKind.MemberReference
            && _md.GetMemberReference((MemberReferenceHandle)token) is { Parent.Kind: HandleKind.TypeSpecification } item
            && Sig(item.Parent) is GenericSig tuple && BuiltinGeneric(tuple) is { } builtin
            && builtin.InstanceFields.Find(f => f.Name == _md.GetString(item.Name)) is { } itemField && !wantsStatic)
        {
            return itemField;
        }

        if (token.Kind == HandleKind.MemberReference && op == ILOpCode.Ldsfld)
        {
            var reference = _md.GetMemberReference((MemberReferenceHandle)token);
            if (reference.Parent.Kind == HandleKind.TypeReference
                && _host.Binding($"{CilSignatureProvider.TypeName(_md, (TypeReferenceHandle)reference.Parent)}::{_md.GetString(reference.Name)}") is { IsField: true } binding)
            {
                return binding;
            }
        }

        return Refuse($"it uses the field {Describe(token)}, which scripts cannot.");
    }

    private string Describe(EntityHandle token)
    {
        if (token.Kind == HandleKind.MemberReference)
        {
            var reference = _md.GetMemberReference((MemberReferenceHandle)token);
            var parent = reference.Parent.Kind is HandleKind.TypeReference or HandleKind.TypeDefinition or HandleKind.TypeSpecification
                ? Sig(reference.Parent).Name
                : "?";
            return $"{parent}::{_md.GetString(reference.Name)}";
        }

        return token.Kind == HandleKind.MethodDefinition ? _md.GetString(_md.GetMethodDefinition((MethodDefinitionHandle)token).Name) : "a member";
    }

    private static bool Supported(ILOpCode op) => op switch
    {
        ILOpCode.Nop or ILOpCode.Ldnull or ILOpCode.Dup or ILOpCode.Pop or ILOpCode.Ret => true,
        ILOpCode.Throw or ILOpCode.Rethrow or ILOpCode.Endfinally or ILOpCode.Endfilter => true,
        >= ILOpCode.Ldind_i1 and <= ILOpCode.Stind_r8 => true,
        >= ILOpCode.Add and <= ILOpCode.Conv_u8 => true,
        ILOpCode.Conv_r_un or ILOpCode.Ldlen or ILOpCode.Ckfinite => true,
        >= ILOpCode.Ldelem_i1 and <= ILOpCode.Stelem_ref => true,
        >= ILOpCode.Conv_ovf_i1_un and <= ILOpCode.Conv_ovf_u_un => true,
        >= ILOpCode.Conv_ovf_i1 and <= ILOpCode.Conv_ovf_u8 => true,
        ILOpCode.Conv_u2 or ILOpCode.Conv_u1 or ILOpCode.Conv_i or ILOpCode.Conv_ovf_i or ILOpCode.Conv_ovf_u => true,
        >= ILOpCode.Add_ovf and <= ILOpCode.Sub_ovf_un => true,
        ILOpCode.Stind_i or ILOpCode.Conv_u => true,
        >= ILOpCode.Ceq and <= ILOpCode.Clt_un => true,
        _ => false,
    };
}
