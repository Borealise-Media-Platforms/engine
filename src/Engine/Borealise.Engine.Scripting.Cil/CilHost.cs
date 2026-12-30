// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

namespace Borealise.Engine.Scripting.Cil;

/// <summary>A host function's arguments (<c>this</c> first for instance methods), addresses already dereferenced.</summary>
public readonly ref struct CilCall
{
    private readonly CilExecution _execution;
    private readonly ReadOnlySpan<CilValue> _raw;
    private readonly CilHostCall? _host;

    internal CilCall(CilExecution execution, ReadOnlySpan<CilValue> arguments, ReadOnlySpan<CilValue> raw = default, CilHostCall? host = null)
    {
        _execution = execution;
        Arguments = arguments;
        _raw = raw;
        _host = host;
    }

    internal CilHostCall? Host => _host;

    internal CilExecution Execution => _execution;

    /// <summary>An argument as the guest passed it: an address stays an address (a <c>ref</c> argument).</summary>
    internal CilValue Raw(int index) => (uint)index < (uint)_raw.Length ? _raw[index] : this[index];

    /// <summary>Runs a guest delegate (one a guest passed to this host method) with these arguments, under this call's budgets.</summary>
    public CilValue Invoke(CilCallback target, params ReadOnlySpan<CilValue> arguments) => _execution.Invoke(target, arguments);

    /// <summary>The instantiated generic type the method was called on (<c>List&lt;int&gt;</c>, with its type arguments); null otherwise.</summary>
    internal CilSlot? Type => _host?.Type;

    /// <summary>The type arguments of a generic method (<c>T</c> of <c>Max&lt;T&gt;</c>).</summary>
    internal IReadOnlyList<CilSlot> MethodArguments => _host?.MethodArguments ?? [];

    /// <summary>A value of a type argument as the host sees it: a boxed primitive (<c>int</c>, <c>bool</c>), or the reference.</summary>
    internal static object? AsObject(CilValue value, CilSlot type) => type.IsPrimitive ? type.Box(value) : CilSlot.Reference(value);

    public ReadOnlySpan<CilValue> Arguments { get; }

    /// <summary>An argument; a guest that passed fewer than the host method takes faults (its IL lied about the signature).</summary>
    public CilValue this[int index] => (uint)index < (uint)Arguments.Length
        ? Arguments[index]
        : throw CilFault.InvalidProgram("calls a host method with fewer arguments than it takes");

    public int Int32(int index) => (int)CilSlot.Integer(this[index]);

    public long Int64(int index) => CilSlot.Integer(this[index]);

    public double Double(int index) => CilSlot.Float(this[index]);

    public string? String(int index) => CilSlot.Reference(this[index]) switch
    {
        null => null,
        string s => s,
        var other => throw CilFault.InvalidCast(other, "System.String"),
    };

    /// <summary>A reference argument that must not be null.</summary>
    public object Object(int index) => CilSlot.Reference(this[index]) ?? throw CilFault.NullReference();

    /// <summary>Work the host did for this call, in instructions: one that looks through a list, or runs other guest code, says so, or a loop of such calls has no end.</summary>
    public void Work(long instructions) => _execution.Work(instructions);

    /// <summary>The guest type a generic method is called with (<c>GetScript&lt;Door&gt;()</c>); null when it is not one of the guest's.</summary>
    public CilType? GuestType(int argument) => argument < MethodArguments.Count ? MethodArguments[argument].Guest : null;

    /// <summary>An array of host objects of a type named with <see cref="CilHost.Type"/>, counted against the budget.</summary>
    public CilValue ReturnArray(string elementType, Type type, IReadOnlyCollection<object?> items) => ReturnArray(CilSlot.HostReference(elementType, type), items);

    /// <summary>An array of guest objects of the type a generic method is called with.</summary>
    public CilValue ReturnArray(int argument, IReadOnlyCollection<object?> items) => ReturnArray(MethodArguments[argument], items);

    private CilValue ReturnArray(CilSlot element, IReadOnlyCollection<object?> items)
    {
        _execution.CheckLength(items.Count);
        _execution.Charge(items.Count + 1);
        return CilValue.Ref(new CilArray(element, [.. items.Select(i => CilValue.Ref(i))]));
    }

    /// <summary>Writes through a <c>ref</c> or <c>out</c> argument.</summary>
    public void Store(int index, CilValue value)
    {
        if ((uint)index >= (uint)_raw.Length || _raw[index].Kind != CilKind.Address)
        {
            throw CilFault.InvalidProgram("passes a value where a host method takes a ref");
        }

        _raw[index].AsAddress.Store(value);
    }

    /// <summary>A string the host made: counted against the budget, refused when over the longest string allowed.</summary>
    public CilValue Return(string value) => CilValue.Ref(_execution.ChargeString(value));

    /// <summary>What <c>ToString()</c> gives for a value, guest overrides included.</summary>
    public string? Display(CilValue value) => _execution.Display(value);

    /// <summary>A guest's virtual <c>Equals</c> (or reference and value equality for host objects).</summary>
    public bool ValueEquals(object? left, object? right) => _execution.ValueEquals(left, right);

    /// <summary>A guest's virtual <c>GetHashCode</c>.</summary>
    public int HashCode(object value) => _execution.HashCode(value);
}

public delegate CilValue CilHostFunction(CilCall call);

/// <summary>A host method or static field the guest may use, by the signature its IL names.</summary>
internal sealed record CilBinding(string Signature, CilHostFunction Function, bool IsField);

/// <summary>
/// What a guest may use outside itself: every host method and static field, by full signature
/// (<c>System.Math::Max(System.Int32,System.Int32)</c>), and the host types it may name. Everything else is refused when
/// the assembly loads. The binding is the allowlist: there is no reflection behind it, so it works ahead of time too.
/// </summary>
public sealed class CilHost
{
    private readonly Dictionary<string, CilBinding> _bindings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _delegates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CilType> _baseClasses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Type> _types = new(StringComparer.Ordinal)
    {
        ["System.Object"] = typeof(object),
        ["System.String"] = typeof(string),
        ["System.ValueType"] = typeof(ValueType),
        ["System.Enum"] = typeof(Enum),
    };

    /// <summary>Lets the guest call a host method. Instance methods get <c>this</c> as the first argument.</summary>
    public CilHost Method(string signature, CilHostFunction function)
    {
        _bindings[signature] = new CilBinding(signature, function, IsField: false);
        return this;
    }

    /// <summary>Lets the guest read a host static field (<c>System.String::Empty</c>).</summary>
    public CilHost StaticField(string signature, Func<CilValue> value)
    {
        _bindings[signature] = new CilBinding(signature, _ => value(), IsField: true);
        return this;
    }

    /// <summary>Lets the guest name a host reference type in signatures, casts and type tests.</summary>
    public CilHost Type(string fullName, Type type)
    {
        _types[fullName] = type;
        return this;
    }

    /// <summary>
    /// Lets the guest use a delegate type (<c>System.Action`1</c>, open for a generic one) whose delegates take this many
    /// parameters: make delegates of it, invoke them and pass them to the host, which gets a <see cref="CilCallback"/>.
    /// </summary>
    public CilHost Delegate(string fullName, int parameters)
    {
        _delegates[fullName] = parameters;
        return Type(fullName, typeof(CilCallback));
    }

    /// <summary>
    /// Lets guest classes derive from a host class (<c>class Lamp : Api.Behaviour</c>) that has no fields: its
    /// parameterless constructor does nothing, and the members the guest calls are bound with <see cref="Method"/> like
    /// any other, <c>this</c> being the guest's own object. <paramref name="events"/> are its virtual methods, each
    /// <c>void Name()</c> doing nothing, for guests to override (<c>public override void Interact()</c>).
    /// </summary>
    public CilHost BaseClass(string fullName, params string[] events)
    {
        ArgumentNullException.ThrowIfNull(events);
        var type = new CilType(fullName, isValueType: false, isInterface: false) { Initialized = true };
        foreach (var name in events)
        {
            var method = new CilMethod(type, name)
            {
                IsVirtual = true,
                IsNewSlot = true,
                ParameterSlots = [],
                Native = (_, _) => default,
                Key = name + "()",
                OpenKey = name + "()",
            };
            method.Slot = method;
            type.MethodList.Add(method);
            type.VirtualTable[method] = method;
        }

        _baseClasses[fullName] = type;
        return Method($"{fullName}::.ctor()", _ => default);
    }

    internal CilType? HostBaseClass(string fullName) => _baseClasses.GetValueOrDefault(fullName);

    internal CilBinding? Binding(string signature) => _bindings.GetValueOrDefault(signature);

    /// <summary>How many parameters the delegate type's delegates take; null when it is not a delegate type the host names.</summary>
    internal int? DelegateArity(string fullName) => _delegates.TryGetValue(fullName, out var arity) ? arity : null;

    internal Type? HostType(string fullName) => _types.GetValueOrDefault(fullName);

    /// <summary>
    /// The base library a script needs and nothing that reaches outside it: object, strings (ordinal, invariant
    /// culture), primitives' formatting and math. Hosts add their own API on top.
    /// </summary>
    public static CilHost Standard() => CilStandardLibrary.Add(new CilHost());
}
