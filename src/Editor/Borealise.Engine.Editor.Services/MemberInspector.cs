// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Reflection;
using System.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Editor.Services;

public enum MemberKind
{
    Unsupported,
    Float,
    Int,
    Bool,
    String,
    AssetPath,
    AssetReference,
    Vector2,
    Vector3,
    Color,
    Enum,
    GameObjectReference,
    ComponentReference,
    Rect,

    /// <summary>Four numbers: left, top, right, bottom.</summary>
    Vector4,

    /// <summary>A whole or real number of another size than Int and Float.</summary>
    Number,

    /// <summary>A class or struct with settings of its own (<see cref="InspectableMember.Parts"/>).</summary>
    Object,

    /// <summary>An array, a <see cref="List{T}"/> or an <see cref="IReadOnlyList{T}"/> of values the inspector can edit (<see cref="InspectableMember.Element"/>).</summary>
    List,
}

/// <summary>A persisted component member as the inspector sees it: display name, kind, and safe get/set.</summary>
public sealed class InspectableMember
{
    private readonly MemberInfo _member;
    private readonly ShowWhenAttribute[] _when = [];

    internal InspectableMember(MemberInfo member)
    {
        _member = member;
        Type = member is FieldInfo f ? f.FieldType : ((PropertyInfo)member).PropertyType;
        DisplayName = Nicify(member.Name);
        (Name, Owner) = (member.Name, member.DeclaringType);
        AssetExtensions = member.GetCustomAttribute<AssetPathAttribute>()?.Extensions;
        AssetType = member.GetCustomAttribute<AssetTypeAttribute>()?.Type;
        TakesCuts = AssetType == Serialization.AssetTypes.Texture && member.GetCustomAttribute<AssetTypeAttribute>() is { WholeOnly: false };
        Kind = Classify(Type, AssetExtensions is not null);
        (Header, Tooltip) = (member.GetCustomAttribute<HeaderAttribute>()?.Text, member.GetCustomAttribute<TooltipAttribute>()?.Text);
        Space = member.GetCustomAttribute<SpaceAttribute>()?.Height ?? 0f;
        IsPhysicsLayer = Type == typeof(int) && member.GetCustomAttribute<PhysicsLayerAttribute>() is not null;
        IsSortingLayer = Type == typeof(int) && member.GetCustomAttribute<SortingLayerAttribute>() is not null;
        (Range, Lines) = Limits(member);
        _when = [.. member.GetCustomAttributes<ShowWhenAttribute>()];
        var element = Type.IsArray && Type.GetArrayRank() == 1 ? Type.GetElementType() : Type.IsGenericType && (Type.GetGenericTypeDefinition() == typeof(List<>) || Type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)) ? Type.GetGenericArguments()[0] : null;
        if (element is not null && Classify(element, isAssetPath: false) != MemberKind.Unsupported)
        {
            (Kind, Element) = (MemberKind.List, new InspectableMember(member, element, AssetType));
        }
    }

    private InspectableMember(MemberInfo list, Type element, string? assetType)
    {
        (_member, Type, DisplayName, AssetType, Kind) = (list, element, "", assetType, Classify(element, isAssetPath: false));
        (Range, Lines) = Limits(list);
    }

    private static ((double Min, double Max)? Range, int Lines) Limits(MemberInfo member) =>
        (member.GetCustomAttribute<RangeAttribute>() is { } range ? (range.Min, range.Max) : null, member.GetCustomAttribute<MultilineAttribute>()?.Lines ?? 1);

    /// <summary>The words over it (<see cref="HeaderAttribute"/>), and the empty space over those.</summary>
    public string? Header { get; }

    public float Space { get; }

    /// <summary>The number of a collision layer (<see cref="PhysicsLayerAttribute"/>), shown by its name.</summary>
    public bool IsPhysicsLayer { get; }

    /// <summary>The number of a layer for drawing (<see cref="SortingLayerAttribute"/>), shown by its name.</summary>
    public bool IsSortingLayer { get; }

    /// <summary>What its author says about it (<see cref="TooltipAttribute"/>).</summary>
    public string? Tooltip { get; }

    /// <summary>What a number has to be between (<see cref="RangeAttribute"/>); of a list, each of its numbers.</summary>
    public (double Min, double Max)? Range { get; }

    /// <summary>Whether it is shown for this component as it is now (<see cref="ShowWhenAttribute"/>). It is when what it names is not there.</summary>
    public bool Applies(object component)
    {
        ArgumentNullException.ThrowIfNull(component);
        foreach (var when in _when)
        {
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var type = component.GetType();
            if (type.GetProperty(when.Member, Any) is { CanRead: true } property ? !when.Values.Contains(property.GetValue(component)) : type.GetField(when.Member, Any) is { } field && !when.Values.Contains(field.GetValue(component)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>How many lines a text shows (<see cref="MultilineAttribute"/>).</summary>
    public int Lines { get; } = 1;

    /// <summary>What a <see cref="MemberKind.List"/> holds: its kind and type. It has no value of its own.</summary>
    public InspectableMember? Element { get; }

    /// <summary>A new list or array of this member's type with <paramref name="values"/>.</summary>
    public System.Collections.IList NewList(IReadOnlyList<object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var array = Array.CreateInstance((Element ?? throw new InvalidOperationException($"{DisplayName} is not a list.")).Type, values.Count);
        for (var i = 0; i < values.Count; i++)
        {
            array.SetValue(values[i], i);
        }

        return Type.IsInstanceOfType(array) ? array : (System.Collections.IList)Activator.CreateInstance(Type, array)!;
    }

    /// <summary>What a new entry of a list starts as.</summary>
    public object? NewValue() => Kind == MemberKind.Object ? Activator.CreateInstance(Type) : Type == typeof(string) ? "" : Type == typeof(Color) ? Color.White : Type.IsValueType ? Activator.CreateInstance(Type) : null;

    public string DisplayName { get; }

    /// <summary>The member's name in code, and the type that declares it (null for a list's element).</summary>
    public string Name { get; } = "";

    public Type? Owner { get; }

    /// <summary>The settings in an <see cref="MemberKind.Object"/>, as scenes save them: public fields, and properties that can be read and set.</summary>
    public IReadOnlyList<InspectableMember> Parts => _parts ??= Kind == MemberKind.Object ? [.. PartsOf(Type).Select(m => new InspectableMember(m))] : [];

    private IReadOnlyList<InspectableMember>? _parts;

    /// <summary>For one of the <see cref="Parts"/>: a copy of <paramref name="owner"/> with this part changed, so nothing else that holds the owner changes with it. Null when it refused.</summary>
    public object? ChangedIn(object owner, object? to)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var copy = Clone.Invoke(owner, null)!;
        return TrySetValue(copy, to, out _) ? copy : null;
    }

    private static readonly MethodInfo Clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static IEnumerable<MemberInfo> PartsOf(Type type) => type.GetMembers(BindingFlags.Instance | BindingFlags.Public)
        .Where(m => m switch
        {
            FieldInfo field => !field.IsInitOnly,
            PropertyInfo property => property is { CanRead: true, SetMethod.IsPublic: true } && property.GetIndexParameters().Length == 0,
            _ => false,
        } && !m.IsDefined(typeof(HideInInspectorAttribute), inherit: true) && !m.IsDefined(typeof(DontSerializeAttribute), inherit: true) && !m.IsDefined(typeof(Newtonsoft.Json.JsonIgnoreAttribute), inherit: true));

    public Type Type { get; }

    public MemberKind Kind { get; }

    /// <summary>Accepted extensions for <see cref="MemberKind.AssetPath"/>; empty means any file.</summary>
    public IReadOnlyList<string>? AssetExtensions { get; }

    /// <summary>Required asset type for <see cref="MemberKind.AssetReference"/>; null accepts any asset.</summary>
    public string? AssetType { get; }

    /// <summary>Whether a picture cut out of a texture can be put here, not only a whole one.</summary>
    public bool TakesCuts { get; }

    public bool AcceptsAssetType(string? assetType) =>
        Kind == MemberKind.AssetReference && assetType is not null && (AssetType is null || Serialization.AssetTypes.Fits(assetType, AssetType));

    public object? GetValue(object component) =>
        _member is FieldInfo f ? f.GetValue(component) : ((PropertyInfo)_member).GetValue(component);

    /// <summary>Sets the value; property validation failures are returned as <paramref name="error"/> instead of thrown.</summary>
    public bool TrySetValue(object component, object? value, out string? error)
    {
        error = null;
        try
        {
            if (_member is FieldInfo field)
            {
                field.SetValue(component, value);
            }
            else
            {
                ((PropertyInfo)_member).SetValue(component, value);
            }

            return true;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is ArgumentException inner)
        {
            error = $"{DisplayName}: {inner.Message}";
            return false;
        }
        catch (ArgumentException ex)
        {
            error = $"{DisplayName}: {ex.Message}";
            return false;
        }
    }

    public bool AcceptsAsset(string relativePath) =>
        Kind == MemberKind.AssetPath && (AssetExtensions!.Count == 0 || AssetExtensions.Contains(Path.GetExtension(relativePath), StringComparer.OrdinalIgnoreCase));

    /// <summary>"orthographicSize" / "_secret" -> "Orthographic Size" / "Secret".</summary>
    public static string Nicify(string name)
    {
        var trimmed = name.TrimStart('_');
        var builder = new StringBuilder(trimmed.Length + 4);
        for (var i = 0; i < trimmed.Length; i++)
        {
            var c = trimmed[i];
            if (i == 0)
            {
                builder.Append(char.ToUpperInvariant(c));
            }
            else
            {
                // "2D" and "3D" are one word: Box Collider 2D
                var dimension = c is '2' or '3' && i + 1 < trimmed.Length && trimmed[i + 1] == 'D';
                if (dimension || (char.IsUpper(c) && !char.IsUpper(trimmed[i - 1]) && !(c == 'D' && trimmed[i - 1] is ('2' or '3'))))
                {
                    builder.Append(' ');
                }

                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static bool HasParts(Type type) =>
        !type.IsAbstract && !type.IsPrimitive && !type.IsPointer && !typeof(System.Collections.IEnumerable).IsAssignableFrom(type) && !typeof(Delegate).IsAssignableFrom(type)
        && type.Namespace?.StartsWith("System", StringComparison.Ordinal) != true && (type.IsValueType || type.GetConstructor(Type.EmptyTypes) is not null) && PartsOf(type).Any();

    private static MemberKind Classify(Type type, bool isAssetPath) => type switch
    {
        _ when type == typeof(float) => MemberKind.Float,
        _ when type == typeof(int) => MemberKind.Int,
        _ when type == typeof(bool) => MemberKind.Bool,
        _ when type == typeof(string) => isAssetPath ? MemberKind.AssetPath : MemberKind.String,
        _ when type == typeof(AssetRef) => MemberKind.AssetReference,
        _ when type == typeof(Vector2) => MemberKind.Vector2,
        _ when type == typeof(Vector3) => MemberKind.Vector3,
        _ when type == typeof(Vector4) => MemberKind.Vector4,
        _ when type == typeof(Color) => MemberKind.Color,
        _ when type == typeof(Rect) => MemberKind.Rect,
        _ when type.IsEnum => MemberKind.Enum,
        _ when type == typeof(GameObject) => MemberKind.GameObjectReference,
        _ when typeof(Component).IsAssignableFrom(type) => MemberKind.ComponentReference,
        _ when type == typeof(double) || type == typeof(long) || type == typeof(short) || type == typeof(byte) || type == typeof(uint) || type == typeof(ushort) || type == typeof(sbyte) || type == typeof(ulong) || type == typeof(decimal) => MemberKind.Number,
        _ when HasParts(type) => MemberKind.Object,
        _ => MemberKind.Unsupported,
    };
}

public static class MemberInspector
{
    public static IReadOnlyList<InspectableMember> GetMembers(Type componentType) =>
        [.. ComponentTypeInfo.Get(componentType).SerializableMembers
            .Where(m => !m.IsDefined(typeof(HideInInspectorAttribute), inherit: true))
            .Select(m => new InspectableMember(m))];

    /// <summary>
    /// Resolves a dragged GameObject into a value for a reference member: the object itself, or its component of the
    /// member's type. Null when the object has no such component.
    /// </summary>
    public static object? ResolveReference(InspectableMember member, GameObject dropped)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(dropped);
        return member.Kind switch
        {
            MemberKind.GameObjectReference => dropped,
            MemberKind.ComponentReference => dropped.Components.FirstOrDefault(c => !c.IsDestroyed && member.Type.IsInstanceOfType(c)),
            _ => null,
        };
    }
}
