// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.GameAssemblies;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

/// <summary>Why a component of a scene has no class, in words for its owner.</summary>
/// <param name="Text">What happened and what to do.</param>
/// <param name="File">The file it is about, to open at <paramref name="Line"/>; null when there is none.</param>
/// <param name="CanCreate">A new script of this name would bring it back.</param>
public sealed record MissingReason(string Text, string? File = null, int Line = 0, bool CanCreate = false);

/// <summary>Components whose class is gone: why, which class they probably meant, and giving them that one with their values kept.</summary>
public static class MissingScripts
{
    private const string Blocks = "Blocks.";

    public static MissingReason Explain(string typeId, ScriptState state, IReadOnlyList<ScriptDiagnostic> diagnostics, IReadOnlyList<ScriptClass> classes)
    {
        ArgumentNullException.ThrowIfNull(typeId);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(classes);
        var name = NameOf(typeId);
        if (state == ScriptState.Compiling)
        {
            return new($"The scripts are being compiled. '{name}' comes back when that is done.");
        }

        var here = classes.FirstOrDefault(c => c.Id == typeId);
        if (state == ScriptState.Failed && here is not null)
        {
            var error = diagnostics.FirstOrDefault(d => d.Severity == ScriptDiagnosticSeverity.Error);
            return error is null
                ? new($"The scripts do not compile, so '{name}' cannot be used until they do. The Console has the reason.", here.File, here.Line)
                : new($"The scripts do not compile, so '{name}' cannot be used until they do. The first error: {error.Message}", error.File ?? here.File, error.File is null ? here.Line : error.Line);
        }

        if (here is not null)
        {
            return new($"There is a class {name}, but not one an object can have: it has to be public, not abstract, and a Component.", here.File, here.Line);
        }

        if (typeId.StartsWith("Borealise.Engine.", StringComparison.Ordinal))
        {
            return new($"'{name}' is a part of the engine that this project does not have: a 3D part in a 2D project or the other way round, or one of another version of the engine.");
        }

        if (typeId.StartsWith(Blocks, StringComparison.Ordinal))
        {
            return new($"'{name}' was made of blocks, and no blocks of this name are left: they were deleted or renamed.");
        }

        if (classes.FirstOrDefault(c => c.Name == name) is { } moved)
        {
            return new($"The class {name} is now called {moved.Id}; the scene still asks for {typeId}. Its namespace was changed.", moved.File, moved.Line);
        }

        var broken = state == ScriptState.Failed ? " The scripts do not compile either, so a new class would not be seen before that is mended." : "";
        return new($"No script of the project has a class {name}: it was deleted or renamed.{broken}", CanCreate: ScriptTemplates.IsValidName(name));
    }

    /// <summary>The types that could be meant, the likeliest first: by the name, and by how many of the kept values they have a place for.</summary>
    public static IReadOnlyList<Type> Closest(string typeId, JObject values, IEnumerable<Type> types)
    {
        ArgumentNullException.ThrowIfNull(typeId);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(types);
        var name = NameOf(typeId);
        var keys = values.Properties().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        double Score(Type type)
        {
            var alike = 1d - (Distance(name.ToUpperInvariant(), type.Name.ToUpperInvariant()) / (double)Math.Max(name.Length, type.Name.Length));
            var places = keys.Count == 0 ? 0d : ComponentTypeInfo.Get(type).SerializableMembers.Count(m => keys.Contains(ComponentTypeInfo.JsonName(m))) / (double)keys.Count;
            return alike + (places * 0.8);
        }

        return [.. types.Select(t => (Type: t, Score: Score(t))).OrderByDescending(t => t.Score).ThenBy(t => t.Type.Name, StringComparer.OrdinalIgnoreCase).Select(t => t.Type)];
    }

    /// <summary>
    /// Makes every component of the edit scene that is missing its <paramref name="typeId"/> one of <paramref name="type"/>, with the
    /// values, ids and places they have, as one undo step. Objects that already have one of that type are left alone: they could not hold two.
    /// </summary>
    /// <returns>How many were changed, and how many left alone.</returns>
    public static (int Changed, int Left) Use(EditorSession session, string typeId, Type type)
    {
        ArgumentNullException.ThrowIfNull(session);
        var id = ComponentRegistry.IdOf(type);
        var scene = JObject.Parse(session.Serializer.Serialize(session.Scene));
        var (changed, left) = (0, 0);
        foreach (var components in scene["gameObjects"]!.Children<JObject>().Select(o => o["components"]).OfType<JArray>())
        {
            foreach (var component in components.Children<JObject>().Where(c => (string?)c["type"] == typeId).ToArray())
            {
                if (components.Any(c => (string?)c["type"] == id))
                {
                    left++;
                    continue;
                }

                component["type"] = id;
                changed++;
            }
        }

        if (changed > 0)
        {
            session.Rewrite(BrlsJson.ToText(scene), "Replace Script");
        }

        return (changed, left);
    }

    /// <summary>The class name in an id: "Moss.Things.Door" is Door.</summary>
    public static string NameOf(string typeId)
    {
        ArgumentNullException.ThrowIfNull(typeId);
        return typeId[(typeId.LastIndexOfAny(['.', '+']) + 1)..];
    }

    /// <summary>
    /// The fields a script for these values needs, as C# lines, with a class for every group of settings among them. A value whose type cannot
    /// be told gets a comment instead: without a field the scene would lose it when it is saved.
    /// </summary>
    public static IReadOnlyList<string> Fields(JObject values)
    {
        ArgumentNullException.ThrowIfNull(values);
        List<string> classes = [];
        var fields = Fields(values, "", classes);
        return [.. fields, .. classes];
    }

    private static List<string> Fields(JObject values, string prefix, List<string> classes)
    {
        List<string> lines = [];
        foreach (var value in values.Properties().Where(p => p.Value is not (JValue { Value: null } or JArray { Count: 0 } or JObject { Count: 0 }))) // empty: nothing to lose
        {
            var name = ScriptTemplates.IsValidName(value.Name) ? char.ToUpperInvariant(value.Name[0]) + value.Name[1..] : null;
            if (name is null || TypeOf([value.Value], $"{prefix}{name}Settings", classes) is not { } type)
            {
                lines.Add($"// The scene also has a value \"{value.Name}\" whose type cannot be told: add a field for it before saving the scene.");
                continue;
            }

            var start = type == "string" ? " = \"\"" : type.StartsWith("List<", StringComparison.Ordinal) ? " = []" : type.EndsWith("Settings", StringComparison.Ordinal) ? " = new()" : "";
            lines.Add($"public {type} {name}{start};");
        }

        return lines;
    }

    /// <summary>The one type that holds all these values: the entries of a list may be a whole number, then a fraction, or say different settings.</summary>
    private static string? TypeOf(IReadOnlyList<JToken> values, string className, List<string> classes)
    {
        if (values.All(v => v is JArray))
        {
            return values.SelectMany(v => v).ToList() is { Count: > 0 } entries && TypeOf(entries, className, classes) is { } element && !element.StartsWith("List<", StringComparison.Ordinal)
                ? $"List<{element.TrimEnd('?')}>"
                : null;
        }

        var types = values.Select(TypeOf).Distinct().ToList();
        if (types.Count == 1 && types[0] is { } same)
        {
            return same;
        }

        if (types.TrueForAll(t => t is "int" or "float"))
        {
            return "float";
        }

        if (!values.All(v => v is JObject) || types.Exists(t => t is not null))
        {
            return null;
        }

        var all = new JObject();
        foreach (var value in values.Cast<JObject>())
        {
            all.Merge(value.DeepClone());
        }

        List<string> within = [];
        var fields = Fields(all, className[..^"Settings".Length], within);
        classes.Add($"\n    public sealed class {className}\n    {{\n{string.Concat(fields.Select(f => $"        {f}\n"))}    }}");
        classes.AddRange(within);
        return className;
    }

    private static string? TypeOf(JToken value) => value switch
    {
        { Type: JTokenType.Integer } => "int",
        { Type: JTokenType.Float } => "float",
        { Type: JTokenType.Boolean } => "bool",
        JValue { Value: string text } when AssetRef.TryParse(text, out _) => nameof(AssetRef),
        JValue { Value: string text } when Guid.TryParse(text, out _) => $"{nameof(GameObject)}?",
        { Type: JTokenType.String } => "string",
        JObject o when Has(o, "r", "g", "b", "a") => nameof(Color),
        JObject o when Has(o, "x", "y", "width", "height") => nameof(Rect),
        JObject o when Has(o, "x", "y", "z") => nameof(Vector3),
        JObject o when Has(o, "x", "y") => nameof(Vector2),
        _ => null,
    };

    private static bool Has(JObject o, params string[] names) => o.Count == names.Length && names.All(o.ContainsKey);

    private static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var corner = row[0];
            row[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                (corner, row[j]) = (row[j], Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), corner + (a[i - 1] == b[j - 1] ? 0 : 1)));
            }
        }

        return row[^1];
    }
}
