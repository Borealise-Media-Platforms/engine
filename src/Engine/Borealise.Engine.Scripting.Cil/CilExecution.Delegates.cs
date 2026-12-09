// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// Delegates: <c>ldftn</c> and <c>ldvirtftn</c> push the method (resolved by the loader, so only guest methods and host
/// bindings), a delegate type's constructor checks it against the delegate's parameters, and <c>Invoke</c> runs each
/// part in order under the same budgets as any other call.
/// </summary>
internal sealed partial class CilExecution
{
    /// <summary>The method <c>ldvirtftn</c> pushes: the override the object's type runs.</summary>
    private static CilValue VirtualFunction(object function, CilValue self) => function switch
    {
        CilMethod { IsVirtual: true } method => CilValue.Ref(Resolve(method, Receiver(self))),
        CilHostCall { HasThis: true } host => CilValue.Ref(host with { Virtual = true }),
        _ => CilValue.Ref(function),
    };

    /// <summary>A delegate type's <c>.ctor(object, native int)</c>.</summary>
    public static CilValue CreateDelegate(CilCall call)
    {
        var host = call.Host!;
        var (target, function) = (call[0], CilSlot.Reference(call[1]));
        var arity = host.DelegateArity;
        switch (function)
        {
            case CilMethod method when method.ParameterSlots.Length == arity:
                if (method.IsStatic ? CilSlot.Reference(target) is not null : CilSlot.Reference(target) is not CilObject self || !self.Type.IsAssignableTo(method.DeclaringType))
                {
                    throw method.IsStatic || CilSlot.Reference(target) is not null
                        ? CilFault.InvalidProgram($"makes a delegate of {method} on the wrong object")
                        : CilFault.NullReference();
                }

                break;
            case CilHostCall bound when bound.ArgumentCount - (bound.HasThis ? 1 : 0) == arity:
                if (bound.HasThis != CilSlot.Reference(target) is not null)
                {
                    throw bound.HasThis ? CilFault.NullReference() : CilFault.InvalidProgram("closes a delegate over a static host method");
                }

                break;
            default:
                throw CilFault.InvalidProgram($"makes a {host.DeclaringType} of something that is not a method taking {arity} arguments");
        }

        call.Execution.Charge(1);
        var name = call.Type?.Name ?? host.DeclaringType;
        return CilValue.Ref(new CilCallback(name, arity, function, target, function is CilHostCall { Virtual: true }));
    }

    /// <summary>A delegate type's <c>Invoke</c>; <c>ref</c> arguments stay references.</summary>
    public static CilValue InvokeDelegate(CilCall call)
    {
        var target = CilSlot.Reference(call[0]) switch
        {
            null => throw CilFault.NullReference(),
            CilCallback found => found,
            var other => throw CilFault.InvalidCast(other, call.Host!.DeclaringType),
        };
        var arguments = new CilValue[call.Arguments.Length - 1];
        for (var i = 0; i < arguments.Length; i++)
        {
            arguments[i] = call.Raw(i + 1);
        }

        return call.Execution.Invoke(target, arguments);
    }

    public CilValue Invoke(CilCallback target, ReadOnlySpan<CilValue> arguments)
    {
        if (arguments.Length != target.ParameterCount)
        {
            throw CilFault.InvalidProgram($"invokes a {target.TypeName} with {arguments.Length} arguments");
        }

        var result = default(CilValue);
        foreach (var part in target.Parts)
        {
            result = part.Function switch
            {
                CilMethod method => Call(method, Arguments(method, part.Target, arguments)),
                CilHostCall host => CallHost(host, host.HasThis ? [part.Target, .. arguments] : arguments.ToArray(), part.IsVirtual, null),
                _ => throw CilFault.InvalidProgram("invokes a delegate without a method"),
            };
        }

        return result;
    }

    private static CilValue[] Arguments(CilMethod method, CilValue target, ReadOnlySpan<CilValue> arguments)
    {
        var values = new CilValue[method.ArgumentCount];
        var first = 0;
        if (!method.IsStatic)
        {
            values[first++] = target.Reference is CilObject { Type.IsValueType: true } boxed ? Boxed(boxed) : target;
        }

        for (var i = 0; i < arguments.Length; i++)
        {
            values[first + i] = method.ParameterSlots[i].Store(arguments[i]);
        }

        return values;
    }
}
