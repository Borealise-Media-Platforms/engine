// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-11.

using System.Reflection;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace Borealise.Engine.Scenes;

/// <summary>
/// Component members follow <see cref="ComponentTypeInfo.SerializableMembers"/>. Members typed as
/// <see cref="GameObject"/> or a component (or collections of them) are written as ids and resolved on load.
/// One instance per load/save. What it learns about the engine's types is shared: finding that out again took longer than all the rest of making a
/// prefab. What it learns about code that can be unloaded (hot reload) ends with the operation.
/// </summary>
internal sealed class ComponentContractResolver : DefaultContractResolver
{
    private static readonly ComponentContractResolver Shared = new(null);

    public ComponentContractResolver(SceneReferenceConverter? references)
    {
        References = references;
        NamingStrategy = new CamelCaseNamingStrategy();
    }

    /// <summary>Those of this load or save.</summary>
    public SceneReferenceConverter? References { get; }

    public override JsonContract ResolveContract(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return this != Shared && !type.IsCollectible ? Shared.ResolveContract(type) : base.ResolveContract(type);
    }

    public static bool IsReferenceType(Type type) => type == typeof(GameObject) || typeof(Component).IsAssignableFrom(type);

    // Newtonsoft asks TypeDescriptor.GetConverter about every type it has no contract for, and on .NET 10 TypeDescriptor
    // caches the type for good (TypeDescriptor.Refresh does not drop it), so a game code generation could never unload.
    // Game code's own classes and structs become object contracts directly; enums and collections take the usual path,
    // which decides them before asking TypeDescriptor.
    // shortcut: a TypeConverter on a game code type is not used, add one by hand here if a game ever needs it.
    protected override JsonContract CreateContract(Type objectType) =>
        objectType.Assembly.IsCollectible && !objectType.IsEnum && !typeof(System.Collections.IEnumerable).IsAssignableFrom(objectType)
            ? CreateObjectContract(objectType)
            : base.CreateContract(objectType);

    protected override List<MemberInfo> GetSerializableMembers(Type objectType) =>
        typeof(Component).IsAssignableFrom(objectType)
            ? [.. ComponentTypeInfo.Get(objectType).SerializableMembers]
            : base.GetSerializableMembers(objectType);

    protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
    {
        var property = base.CreateProperty(member, memberSerialization);
        if (member.DeclaringType is { } declaring && typeof(Component).IsAssignableFrom(declaring))
        {
            property.PropertyName = ComponentTypeInfo.JsonName(member);
            property.Readable = true;
            property.Writable = true;
            property.Ignored = false;
        }

        var type = property.PropertyType!;
        if (IsReferenceType(type))
        {
            property.Converter = CurrentReferences.Instance;
        }
        else if (ElementType(type) is { } element && IsReferenceType(element))
        {
            property.ItemConverter = CurrentReferences.Instance;
        }

        return property;
    }

    private static Type? ElementType(Type type) =>
        type.IsArray ? type.GetElementType()
        : type.IsGenericType && type.GetGenericArguments() is [var single] && typeof(System.Collections.IEnumerable).IsAssignableFrom(type) ? single
        : null;
}

/// <summary>In shared contracts: hands over to the references of the load or save that is going on.</summary>
internal sealed class CurrentReferences : JsonConverter
{
    public static readonly CurrentReferences Instance = new();

    public override bool CanConvert(Type objectType) => ComponentContractResolver.IsReferenceType(objectType);

    public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer) => Of(serializer).WriteJson(writer, value, serializer);

    public override object? ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer) => Of(serializer).ReadJson(reader, objectType, existingValue, serializer);

    private static SceneReferenceConverter Of(JsonSerializer serializer) =>
        (serializer.ContractResolver as ComponentContractResolver)?.References ?? throw new InvalidOperationException("Objects of a scene are written and read by SceneSerializer only.");
}

/// <summary>
/// Writes scene object references as id strings; on read, resolves them against the scene being loaded: first what is in <c>componentsById</c>,
/// then the rest of the scene.
/// </summary>
internal sealed class SceneReferenceConverter(Scene? scene, Dictionary<Guid, Component>? componentsById, List<SerializationDiagnostic>? diagnostics) : JsonConverter
{
    public override bool CanConvert(Type objectType) => ComponentContractResolver.IsReferenceType(objectType);

    public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
    {
        switch (value)
        {
            case null:
                writer.WriteNull();
                break;
            case GameObject { IsDestroyed: false } gameObject:
                writer.WriteValue(gameObject.Id.ToString());
                break;
            case Component { IsDestroyed: false } component:
                writer.WriteValue(component.Id.ToString()); // A Transform's id is its GameObject's id.
                break;
            default:
                writer.WriteNull(); // Destroyed objects persist as missing references.
                break;
        }
    }

    public override object? ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
    {
        if (reader.TokenType == JsonToken.Null)
        {
            return null;
        }

        if (reader.TokenType != JsonToken.String || !Guid.TryParse((string)reader.Value!, out var id))
        {
            Report(reader, $"Expected an object id string for {objectType.Name}, got {reader.TokenType}.");
            JToken.ReadFrom(reader);
            return null;
        }

        object? resolved = null;
        if (scene?.FindById(id) is { } gameObject)
        {
            resolved = objectType == typeof(GameObject) ? gameObject : gameObject.Components.FirstOrDefault(objectType.IsInstanceOfType);
        }
        else if ((componentsById?.GetValueOrDefault(id) ?? InScene(id)) is { } component && objectType.IsInstanceOfType(component))
        {
            resolved = component;
        }

        if (resolved is null)
        {
            Report(reader, $"Reference {id} to a {objectType.Name} was not found; set to null.");
        }

        return resolved;
    }

    private Component? InScene(Guid id)
    {
        foreach (var gameObject in scene?.GameObjects ?? [])
        {
            foreach (var component in gameObject.Components)
            {
                if (component.Id == id)
                {
                    return component;
                }
            }
        }

        return null;
    }

    private void Report(JsonReader reader, string message) =>
        diagnostics?.Add(new SerializationDiagnostic(DiagnosticSeverity.Warning, reader.Path, message));
}
