// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

/// <summary>A component copied by its menu: what it was (its saved id, so it outlives a script reload) and its values.</summary>
public sealed record CopiedComponent(string TypeId, string Name, JObject Values);

/// <summary>Copying a component's values to another and putting back what a new one has, by the form scenes are saved in.</summary>
public static class ComponentValues
{
    public static CopiedComponent Copy(Component component)
    {
        ArgumentNullException.ThrowIfNull(component);
        var values = component is Transform transform
            ? new JObject { ["position"] = Write(transform.LocalPosition), ["rotation"] = Write(transform.LocalEulerAngles), ["scale"] = Write(transform.LocalScale) }
            : SceneSerializer.SerializeComponent(component);
        return new CopiedComponent(ComponentRegistry.IdOf(component.GetType()), InspectableMember.Nicify(component.GetType().Name), values);
    }

    /// <summary>Whether the values are those of a component of this type.</summary>
    public static bool Fits(CopiedComponent? copied, Component component)
    {
        ArgumentNullException.ThrowIfNull(component);
        return copied is not null && copied.TypeId == ComponentRegistry.IdOf(component.GetType());
    }

    /// <summary>Gives <paramref name="component"/> the copied values; its place in the object, its id and its switch stay its own.</summary>
    public static IReadOnlyList<SerializationDiagnostic> Paste(CopiedComponent copied, Component component)
    {
        ArgumentNullException.ThrowIfNull(copied);
        ArgumentNullException.ThrowIfNull(component);
        if (component is not Transform transform)
        {
            return SceneSerializer.PopulateComponent(component, (JObject)copied.Values.DeepClone());
        }

        (transform.LocalPosition, transform.LocalEulerAngles, transform.LocalScale) = (Read("position"), Read("rotation"), Read("scale"));
        return [];

        Mathematics.Vector3 Read(string name) => copied.Values[name] is JArray { Count: 3 } v ? new((float)v[0], (float)v[1], (float)v[2]) : Mathematics.Vector3.Zero;
    }

    /// <summary>What a component of this type has when it was just added.</summary>
    public static CopiedComponent Defaults(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var gameObject = new Scene("New").CreateGameObject("New");
        return Copy(type == typeof(Transform) ? gameObject.Transform : gameObject.AddComponent(type));
    }

    private static JArray Write(Mathematics.Vector3 v) => new(v.X, v.Y, v.Z);
}
