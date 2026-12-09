// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-06.

using System.Collections.Generic;

// The runtime's exceptions are created only to read their default messages, never thrown.
#pragma warning disable CA2201

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// Types the interpreter defines itself, so guest code can derive from them and use them as if they were the base
/// library's: the common exceptions (their messages are the runtime's own) and <see cref="IDisposable"/> (for
/// <c>using</c>). Guest types never see the real ones.
/// </summary>
internal static class CilBuiltins
{
    private const string Exception = "System.Exception";
    private const string String = "System.String";

    private static readonly Dictionary<string, CilType> Types = new(StringComparer.Ordinal);

    static CilBuiltins()
    {
        var disposable = Interface("System.IDisposable");
        Abstract(disposable, "Dispose", [], null);
        var enumerator = Interface("System.Collections.IEnumerator");
        Abstract(enumerator, "MoveNext", [], CilSlot.Boolean);
        Abstract(enumerator, "get_Current", [], CilSlot.Object);
        Abstract(enumerator, "Reset", [], null);
        var machine = Interface("System.Runtime.CompilerServices.IAsyncStateMachine");
        Abstract(machine, "MoveNext", [], null);
        Abstract(machine, "SetStateMachine", [CilSlot.GuestType(machine)], null);
        var enumerable = Interface("System.Collections.IEnumerable");
        Abstract(enumerable, "GetEnumerator", [], CilSlot.GuestType(enumerator));

        var root = DefineException();
        Types[Exception] = root;
        Derive("System.SystemException", Exception, () => new SystemException(), m => new SystemException(m));
        Derive("System.InvalidOperationException", "System.SystemException", () => new InvalidOperationException(), m => new InvalidOperationException(m));
        Derive("System.NotSupportedException", "System.SystemException", () => new NotSupportedException(), m => new NotSupportedException(m));
        Derive("System.NotImplementedException", "System.SystemException", () => new NotImplementedException(), m => new NotImplementedException(m));
        Derive("System.FormatException", "System.SystemException", () => new FormatException(), m => new FormatException(m));
        Derive("System.NullReferenceException", "System.SystemException", () => new NullReferenceException(), m => new NullReferenceException(m));
        Derive("System.IndexOutOfRangeException", "System.SystemException", () => new IndexOutOfRangeException(), m => new IndexOutOfRangeException(m));
        Derive("System.InvalidCastException", "System.SystemException", () => new InvalidCastException(), m => new InvalidCastException(m));
        Derive("System.Collections.Generic.KeyNotFoundException", "System.SystemException", () => new KeyNotFoundException(), m => new KeyNotFoundException(m));
        Derive("System.ArithmeticException", "System.SystemException", () => new ArithmeticException(), m => new ArithmeticException(m));
        Derive("System.DivideByZeroException", "System.ArithmeticException", () => new DivideByZeroException(), m => new DivideByZeroException(m));
        Derive("System.OverflowException", "System.ArithmeticException", () => new OverflowException(), m => new OverflowException(m));
        Derive("System.ArgumentException", "System.SystemException", () => new ArgumentException(), m => new ArgumentException(m), (m, p) => new ArgumentException(m, p));
        Derive("System.ArgumentNullException", "System.ArgumentException", () => new ArgumentNullException(), p => new ArgumentNullException(p), (p, m) => new ArgumentNullException(p, m));
        Derive("System.ArgumentOutOfRangeException", "System.ArgumentException", () => new ArgumentOutOfRangeException(), p => new ArgumentOutOfRangeException(p), (p, m) => new ArgumentOutOfRangeException(p, m));
    }

    public static CilType? Find(string fullName) => Types.GetValueOrDefault(fullName);

    /// <summary>A built-in interface (one that is not generic; the loader makes IEnumerable&lt;T&gt; per type argument).</summary>
    public static CilType Interface(string fullName, bool shared = true)
    {
        var type = new CilType(fullName, isValueType: false, isInterface: true) { Initialized = true };
        if (shared)
        {
            Types[fullName] = type;
        }

        return type;
    }

    /// <summary>A method of a built-in interface, for guest types to implement.</summary>
    public static CilMethod Abstract(CilType type, string name, CilSlot[] parameters, CilSlot? returns)
    {
        var key = $"{name}({string.Join(",", parameters.Select(p => p.Name))})";
        var method = new CilMethod(type, name)
        {
            IsVirtual = true,
            IsNewSlot = true,
            IsAbstract = true,
            ParameterSlots = parameters,
            Return = returns,
            Key = key,
            OpenKey = key,
        };
        method.Slot = method;
        type.MethodList.Add(method);
        return method;
    }

    /// <summary>A built-in exception with this message, as the sandbox raises it for a fault a handler catches.</summary>
    public static CilObject Create(string type, string message)
    {
        var created = Types[type].NewDefault();
        created.Fields[0] = CilValue.Ref(message);
        return created;
    }

    public static string? MessageOf(CilObject exception) =>
        exception.Type.IsAssignableTo(Types[Exception]) ? exception.Fields[0].Reference as string : null;

    private static CilType DefineException()
    {
        var type = new CilType(Exception, isValueType: false, isInterface: false) { Initialized = true };
        type.AddField(new CilField(type, "_message", isStatic: false, CilSlot.String) { Index = 0 });
        type.AddField(new CilField(type, "_innerException", isStatic: false, CilSlot.GuestType(type)) { Index = 1 });
        type.AddField(new CilField(type, "_paramName", isStatic: false, CilSlot.String) { Index = 2 });
        AddConstructors(type, () => new Exception(), m => new Exception(m), null);

        var message = Method(type, "get_Message", [], CilSlot.String, (_, a) => Self(a).Fields[0]);
        message.IsVirtual = message.IsNewSlot = true;
        type.VirtualTable[message] = message;
        Method(type, "get_InnerException", [], CilSlot.GuestType(type), (_, a) => Self(a).Fields[1]);
        var toString = Method(type, "ToString", [], CilSlot.String, (e, a) => CilValue.Ref(Describe(e, Self(a))));
        toString.IsVirtual = true;
        type.VirtualTable[toString] = toString;
        type.HostOverrides["ToString()"] = toString;
        return type;
    }

    private static void Derive(string name, string baseName, Func<System.Exception> none, Func<string?, System.Exception> one, Func<string?, string?, System.Exception>? two = null)
    {
        var baseType = Types[baseName];
        var type = new CilType(name, isValueType: false, isInterface: false) { Initialized = true, BaseType = baseType };
        type.InstanceFields.AddRange(baseType.InstanceFields);
        foreach (var (slot, implementation) in baseType.VirtualTable)
        {
            type.VirtualTable[slot] = implementation;
        }

        foreach (var (key, implementation) in baseType.HostOverrides)
        {
            type.HostOverrides[key] = implementation;
        }

        AddConstructors(type, none, one, two);
        if (name == "System.ArgumentException")
        {
            var parameter = Method(type, "get_ParamName", [], CilSlot.String, (_, a) => Self(a).Fields[2]);
            parameter.IsVirtual = parameter.IsNewSlot = true;
            type.VirtualTable[parameter] = parameter;
        }

        Types[name] = type;
    }

    /// <summary>The runtime's own constructors make the message, so defaults and parameter notes read as they do natively.</summary>
    private static void AddConstructors(CilType type, Func<System.Exception> none, Func<string?, System.Exception> one, Func<string?, string?, System.Exception>? two)
    {
        Method(type, ".ctor", [], null, (_, a) => Set(a, none(), null));
        Method(type, ".ctor", [CilSlot.String], null, (_, a) => Set(a, one(a[1].Reference as string), null));
        Method(type, ".ctor", [CilSlot.String, CilSlot.GuestType(Types.GetValueOrDefault(Exception) ?? type)], null, (_, a) => Set(a, one(a[1].Reference as string), a[2].Reference));
        if (two is not null)
        {
            Method(type, ".ctor", [CilSlot.String, CilSlot.String], null, (_, a) => Set(a, two(a[1].Reference as string, a[2].Reference as string), null));
        }
    }

    /// <summary>The exception a built-in method runs on; IL that passes anything else is rejected at run time.</summary>
    private static CilObject Self(CilValue[] arguments) =>
        arguments is [{ Reference: CilObject self }, ..] && self.Type.IsAssignableTo(Types[Exception])
            ? self
            : throw CilFault.InvalidProgram("calls an exception's method on something that is not an exception");

    private static CilValue Set(CilValue[] arguments, System.Exception native, object? inner)
    {
        if (inner is not null && (inner is not CilObject candidate || !candidate.Type.IsAssignableTo(Types[Exception])))
        {
            throw CilFault.InvalidCast(inner, Exception);
        }

        var exception = Self(arguments);
        exception.Fields[0] = CilValue.Ref(native.Message);
        exception.Fields[1] = CilValue.Ref(inner);
        exception.Fields[2] = CilValue.Ref((native as ArgumentException)?.ParamName);
        return default;
    }

    private static CilMethod Method(CilType type, string name, CilSlot[] parameters, CilSlot? returns, Func<CilExecution, CilValue[], CilValue> native)
    {
        var method = new CilMethod(type, name)
        {
            ParameterSlots = parameters,
            Return = returns,
            Native = native,
            Key = $"{name}({string.Join(",", parameters.Select(p => p.Name))})",
        };
        method.OpenKey = method.Key;
        method.Slot = method;
        type.MethodList.Add(method);
        return method;
    }

    /// <summary>As Exception.ToString shows it (without a stack trace: guest code has none): type, message, inner exceptions.</summary>
    private static string Describe(CilExecution execution, CilObject exception)
    {
        var message = execution.Display(CallMessage(execution, exception));
        var text = string.IsNullOrEmpty(message) ? exception.Type.FullName : $"{exception.Type.FullName}: {message}";
        return exception.Fields[1].Reference is CilObject inner
            ? $"{text}{Environment.NewLine} ---> {execution.Display(CilValue.Ref(inner))}{Environment.NewLine}   --- End of inner exception stack trace ---"
            : text;
    }

    private static CilValue CallMessage(CilExecution execution, CilObject exception)
    {
        var message = Types[Exception].MethodList.Find(m => m.Name == "get_Message")!;
        return execution.Call(exception.Type.VirtualTable.GetValueOrDefault(message, message), [CilValue.Ref(exception)]);
    }
}
