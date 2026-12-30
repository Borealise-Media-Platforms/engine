// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// A guest assembly loaded into the sandbox: compiled C# run by an interpreter, never by the runtime, so it reaches
/// nothing but what its <see cref="CilHost"/> binds and stops when it spends its <see cref="CilLimits"/>. It works
/// where assemblies cannot be loaded at all (WebAssembly, ahead-of-time builds). Not thread-safe: one thread calls in.
/// See docs/scripting/sandboxed-csharp.md.
/// </summary>
public sealed class CilModule
{
    private readonly Dictionary<string, CilType> _types;
    private readonly CilScheduler _scheduler;

    private CilModule(IReadOnlyList<CilType> types, CilLimits limits)
    {
        Types = types;
        Limits = limits;
        _types = types.ToDictionary(t => t.FullName, StringComparer.Ordinal);
        _scheduler = new CilScheduler(limits);
    }

    public IReadOnlyList<CilType> Types { get; }

    public CilLimits Limits { get; }

    /// <summary>Reads and checks a guest assembly (its PE image); throws <see cref="CilVerificationException"/> listing all it may not do.</summary>
    public static CilModule Load(byte[] image, CilHost host, CilLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(host);
        return new CilModule(CilLoader.Load(image, host), limits ?? new CilLimits());
    }

    /// <summary>Instructions its calls ran since it was loaded, for a host that shows what each script costs.</summary>
    public long Instructions { get; private set; }

    public CilType? FindType(string fullName) => _types.GetValueOrDefault(fullName);

    /// <summary>Runs a delegate the guest gave the host (an event handler, a callback) with fresh budgets.</summary>
    public CilValue Invoke(CilCallback target, params ReadOnlySpan<CilValue> arguments)
    {
        var execution = new CilExecution(Limits, _scheduler);
        try
        {
            return execution.Invoke(target, arguments);
        }
        catch (CilGuestException thrown)
        {
            throw new CilRuntimeException(CilFaultKind.Unhandled, $"Unhandled {thrown.Message}", thrown) { GuestException = thrown.Value };
        }
        finally
        {
            Instructions += execution.Ran;
        }
    }

    /// <summary>
    /// Runs a guest method (with <c>this</c> first for an instance method; a virtual one dispatches on it) with fresh
    /// budgets. Throws <see cref="CilRuntimeException"/> when the guest faults.
    /// </summary>
    public CilValue Invoke(CilMethod method, params ReadOnlySpan<CilValue> arguments)
    {
        ArgumentNullException.ThrowIfNull(method);
        if (arguments.Length != method.ArgumentCount)
        {
            throw new ArgumentException($"{method} takes {method.ArgumentCount} arguments, not {arguments.Length}.", nameof(arguments));
        }

        var execution = new CilExecution(Limits, _scheduler);
        var values = new CilValue[arguments.Length];
        var first = method.IsStatic ? 0 : 1;
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = i < first ? arguments[i] : method.ParameterSlots[i - first].Store(arguments[i]);
        }

        if (!method.IsStatic && method.IsVirtual && values[0].Reference is CilObject target)
        {
            method = target.Type.VirtualTable.GetValueOrDefault(method.DeclaringType.IsInterface ? method : method.Slot, method);
        }

        try
        {
            return execution.Call(method, values);
        }
        catch (CilGuestException thrown)
        {
            throw new CilRuntimeException(CilFaultKind.Unhandled, $"Unhandled {thrown.Message}", thrown)
            {
                Method = method.ToString(),
                GuestException = thrown.Value,
            };
        }
        finally
        {
            Instructions += execution.Ran;
        }
    }

    /// <summary>
    /// The boxed arguments a guest gave in an <c>object[]</c>, for a method called by name: each a number, bool, char, enum value or string of exactly the
    /// parameter's type. False when they do not fit the method.
    /// </summary>
    public static bool TryArguments(CilMethod method, object? boxed, out CilValue[] arguments)
    {
        ArgumentNullException.ThrowIfNull(method);
        arguments = [];
        var given = (boxed as CilArray)?.Items ?? [];
        if (given.Length != method.ParameterSlots.Length)
        {
            return false;
        }

        var values = new CilValue[given.Length];
        for (var i = 0; i < values.Length; i++)
        {
            var (slot, value) = (method.ParameterSlots[i], given[i].Reference);
            if (slot.IsPrimitive ? value?.GetType() != slot.Host : slot.Name != "System.String" || value is not (null or string))
            {
                return false;
            }

            values[i] = slot.IsPrimitive ? slot.Unbox(value) : given[i];
        }

        arguments = values;
        return true;
    }

    /// <summary>
    /// Advances the module's clock by <paramref name="elapsed"/> and resumes the async methods whose awaits finished
    /// (<c>Task.Delay</c>, <c>Task.Yield</c>, the tasks they wait on), all under one set of fresh budgets. Call it once
    /// a frame. A fault stops the tick; the methods not yet resumed run on the next one.
    /// </summary>
    public void Tick(TimeSpan elapsed)
    {
        var execution = new CilExecution(Limits, _scheduler);
        try
        {
            _scheduler.Tick(elapsed, execution);
        }
        catch (CilGuestException thrown)
        {
            throw new CilRuntimeException(CilFaultKind.Unhandled, $"Unhandled {thrown.Message}", thrown) { GuestException = thrown.Value };
        }
        finally
        {
            Instructions += execution.Ran;
        }
    }

    /// <summary>Creates an instance of a guest class with the constructor taking these arguments.</summary>
    public CilObject New(CilType type, params ReadOnlySpan<CilValue> arguments)
    {
        ArgumentNullException.ThrowIfNull(type);
        var count = arguments.Length;
        var constructor = type.MethodList.Find(m => m.Name == ".ctor" && !m.IsStatic && m.ParameterSlots.Length == count)
            ?? throw new ArgumentException($"{type} has no constructor taking {arguments.Length} arguments.", nameof(arguments));
        if (type.IsValueType || type.IsInterface)
        {
            throw new ArgumentException($"{type} is not a class.", nameof(type));
        }

        var created = type.NewDefault();
        var values = new CilValue[arguments.Length + 1];
        values[0] = CilValue.Ref(created);
        arguments.CopyTo(values.AsSpan(1));
        Invoke(constructor, values);
        return created;
    }

    /// <summary>A guest value as a host value: numbers by the type the guest declared, strings, or the guest object itself.</summary>
    public static object? ToHost(CilValue value, Type type) => value.Kind switch
    {
        CilKind.Int32 when type == typeof(bool) => value.AsInt32 != 0,
        CilKind.Int32 when type == typeof(char) => (char)value.AsInt32,
        CilKind.Int32 when type == typeof(byte) => (byte)value.AsInt32,
        CilKind.Int32 when type == typeof(sbyte) => (sbyte)value.AsInt32,
        CilKind.Int32 when type == typeof(short) => (short)value.AsInt32,
        CilKind.Int32 when type == typeof(ushort) => (ushort)value.AsInt32,
        CilKind.Int32 when type == typeof(uint) => (uint)value.AsInt32,
        CilKind.Int32 => value.AsInt32,
        CilKind.Int64 when type == typeof(ulong) => (ulong)value.AsInt64,
        CilKind.Int64 => value.AsInt64,
        CilKind.Float or CilKind.Float32 when type == typeof(float) => (float)value.AsDouble,
        CilKind.Float or CilKind.Float32 => value.AsDouble,
        _ => value.Reference,
    };
}
