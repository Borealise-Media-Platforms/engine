// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-24.

using System.Reflection.Metadata;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>How far the loader has built a type; each step needs the earlier ones of the types it depends on.</summary>
internal enum CilTypePhase
{
    Created,
    Linked,
    LaidOut,
    MethodsDeclared,
    Complete,
}

/// <summary>A class, struct, enum or interface defined by the guest assembly (each instantiation of a generic one is its own).</summary>
public sealed class CilType
{
    private readonly Dictionary<string, CilField> _fieldsByName = new(StringComparer.Ordinal);

    internal CilType(string fullName, bool isValueType, bool isInterface)
    {
        (FullName, IsValueType, IsInterface) = (fullName, isValueType, isInterface);
    }

    public string FullName { get; }

    public bool IsValueType { get; }

    public bool IsInterface { get; }

    /// <summary>The guest base class; null when it is System.Object (or System.ValueType, System.Enum).</summary>
    public CilType? BaseType { get; internal set; }

    public IReadOnlyList<CilMethod> Methods => MethodList;

    internal List<CilMethod> MethodList { get; } = [];

    internal List<CilType> Interfaces { get; } = [];

    /// <summary>The instance fields, inherited ones first; a field's <see cref="CilField.Index"/> is its place here.</summary>
    internal List<CilField> InstanceFields { get; } = [];

    internal List<CilField> StaticFields { get; } = [];

    internal CilValue[] Statics { get; set; } = [];

    /// <summary>The primitive an enum is stored as; null for other types.</summary>
    internal CilSlot? EnumUnderlying { get; set; }

    internal bool IsEnum => EnumUnderlying is not null;

    /// <summary>Each virtual slot (a guest method it or a base declares, or an interface method) to its implementation here.</summary>
    internal Dictionary<CilMethod, CilMethod> VirtualTable { get; } = [];

    /// <summary>Overrides of host virtuals (System.Object's ToString, Equals, GetHashCode), by name and signature.</summary>
    internal Dictionary<string, CilMethod> HostOverrides { get; } = new(StringComparer.Ordinal);

    internal CilMethod? StaticConstructor { get; set; }

    internal bool Initialized { get; set; }

    /// <summary>The definition the type was built from; nil for the built-in types.</summary>
    internal TypeDefinitionHandle Definition { get; init; }

    /// <summary>The type arguments of a generic instantiation (empty otherwise).</summary>
    internal CilGenericContext Context { get; init; } = CilGenericContext.Empty;

    internal CilTypePhase Phase { get; set; }

    /// <summary>A phase of the type is being built: asking for it again is a cycle.</summary>
    internal bool Building { get; set; }

    /// <summary>Generic method definitions, instantiated when the guest calls them with type arguments.</summary>
    internal List<MethodDefinitionHandle> GenericMethods { get; } = [];

    internal void AddField(CilField field)
    {
        (field.IsStatic ? StaticFields : InstanceFields).Add(field);
        _fieldsByName.TryAdd(field.Name, field);
    }

    internal CilField InstanceField(string name) => _fieldsByName.TryGetValue(name, out var field) && !field.IsStatic
        ? field
        : BaseType?.InstanceField(name) ?? throw new KeyNotFoundException($"{FullName} has no instance field {name}.");

    /// <summary>The first method with this name (and parameter count, when given).</summary>
    public CilMethod? FindMethod(string name, int? parameterCount = null) =>
        MethodList.Find(m => m.Name == name && (parameterCount is null || m.Parameters.Count == parameterCount));

    public bool IsAssignableTo(CilType target)
    {
        for (var type = this; type is not null; type = type.BaseType)
        {
            if (type == target || type.Interfaces.Contains(target))
            {
                return true;
            }
        }

        return false;
    }

    internal CilObject NewDefault()
    {
        var fields = new CilValue[InstanceFields.Count];
        foreach (var field in InstanceFields)
        {
            fields[field.Index] = field.Slot.Default();
        }

        return new CilObject(this, fields);
    }

    public override string ToString() => FullName;
}

/// <summary>A field of a guest type.</summary>
public sealed class CilField
{
    internal CilField(CilType declaringType, string name, bool isStatic, CilSlot slot)
    {
        (DeclaringType, Name, IsStatic, Slot) = (declaringType, name, isStatic, slot);
    }

    public CilType DeclaringType { get; }

    public string Name { get; }

    public bool IsStatic { get; }

    internal CilSlot Slot { get; }

    /// <summary>The field's place in its object's fields, or in its type's statics.</summary>
    internal int Index { get; set; }

    /// <summary>The initial bytes of an array initializer (a field with an RVA), read by RuntimeHelpers.InitializeArray.</summary>
    internal byte[]? Data { get; set; }

    internal FieldDefinitionHandle Definition { get; init; }

    /// <summary>The full names of the field's attributes.</summary>
    public IReadOnlyList<string> Attributes { get; init; } = [];

    public override string ToString() => $"{DeclaringType.FullName}::{Name}";
}

/// <summary>A method of a guest type, with its IL already decoded and checked.</summary>
public sealed class CilMethod
{
    internal CilMethod(CilType declaringType, string name)
    {
        (DeclaringType, Name) = (declaringType, name);
    }

    public CilType DeclaringType { get; }

    public string Name { get; }

    public bool IsStatic { get; internal set; }

    public bool IsVirtual { get; internal set; }

    internal bool IsNewSlot { get; set; }

    internal bool IsAbstract { get; set; }

    /// <summary>The virtual slot the method fills: itself when it is new, else the slot of the method it overrides.</summary>
    internal CilMethod Slot { get; set; } = null!;

    public bool IsConstructor => Name is ".ctor" or ".cctor";

    public IReadOnlyList<string> Parameters => ParameterSlots.Select(p => p.Name).ToList();

    /// <summary>The full names of the method's attributes.</summary>
    public IReadOnlyList<string> Attributes { get; init; } = [];

    internal CilSlot[] ParameterSlots { get; set; } = [];

    /// <summary>The return type; null for void.</summary>
    internal CilSlot? Return { get; set; }

    internal CilSlot[] Locals { get; set; } = [];

    internal int MaxStack { get; set; }

    /// <summary>The locals and stack of a finished call, for the next one.</summary>
    internal CilValue[]? SpareLocals { get; set; }

    /// <inheritdoc cref="SpareLocals"/>
    internal CilValue[]? SpareStack { get; set; }

    /// <summary>No address of a local is taken, so nothing can still point into a finished call's locals.</summary>
    internal bool ReusesFrame => _reusesFrame ??= !Array.Exists(Code, i => i.Code == System.Reflection.Metadata.ILOpCode.Ldloca);

    private bool? _reusesFrame;

    internal CilInstruction[] Code { get; set; } = [];

    /// <summary>The try blocks and their handlers, innermost first (as metadata orders them).</summary>
    internal CilRegion[] Regions { get; set; } = [];

    /// <summary>A method the interpreter implements itself (the built-in exceptions'); it has no IL.</summary>
    internal Func<CilExecution, CilValue[], CilValue>? Native { get; set; }

    /// <summary>Arguments with <c>this</c>.</summary>
    internal int ArgumentCount => ParameterSlots.Length + (IsStatic ? 0 : 1);

    /// <summary>Name and parameter types: what an override or an interface implementation matches on.</summary>
    internal string Key { get; set; } = "";

    /// <summary>Name, generic arity and parameter types with generic parameters left open: what member references match on.</summary>
    internal string OpenKey { get; set; } = "";

    internal MethodDefinitionHandle Definition { get; init; }

    /// <summary>The type and method arguments its signature and body are read with.</summary>
    internal CilGenericContext Context { get; init; } = CilGenericContext.Empty;

    public override string ToString() => $"{DeclaringType.FullName}::{Key}";
}
