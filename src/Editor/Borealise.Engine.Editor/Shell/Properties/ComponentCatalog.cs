// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Xml;
using System.Xml.Linq;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>A component type as Add Component lists it.</summary>
/// <param name="About">The first sentence of its class's documentation; empty when it has none.</param>
internal sealed record ComponentEntry(Type Type, string Name, string Group, string About);

/// <summary>The component types that can be added, in groups, and what a typed word finds among them.</summary>
internal static class ComponentCatalog
{
    public const string OwnGroup = "Your Scripts";

    /// <summary>The groups in the order they are shown.</summary>
    public static readonly IReadOnlyList<string> Groups = [OwnGroup, "Rendering", "Animation", "Physics", "Sound", "UI", "Scripting", "Online", "Editor"];

    /// <summary>The engine's assemblies with components, by the documentation the editor carries (its project file lists them).</summary>
    private static readonly HashSet<string> EngineAssemblies = [.. typeof(ComponentCatalog).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("docs/", StringComparison.Ordinal)).Select(n => n["docs/".Length..^".xml".Length])];

    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> EngineDocs = new(StringComparer.Ordinal);

    /// <param name="sources">The project's own C# files' texts, for what they say about their classes; read only when there are own types.</param>
    public static IReadOnlyList<ComponentEntry> List(IEnumerable<Type> types, Func<IEnumerable<string>> sources)
    {
        ArgumentNullException.ThrowIfNull(types);
        var own = new Lazy<string[]>(() => [.. sources()]);
        return
        [
            .. types.Select(type =>
            {
                var group = GroupOf(type);
                return new ComponentEntry(type, InspectableMember.Nicify(type.Name), group, group == OwnGroup ? OwnDoc(type.Name, own.Value) : EngineDoc(type));
            }).OrderBy(e => Groups.ToList().IndexOf(e.Group)).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase),
        ];
    }

    public static string GroupOf(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var assembly = type.Assembly.GetName().Name ?? "";
        const string engine = "Borealise.Engine.";
        if (!EngineAssemblies.Contains(assembly))
        {
            return OwnGroup;
        }

        var (name, module) = (type.Name, assembly[engine.Length..]);
        return module switch
        {
            _ when name == "HierarchyStyle" => "Editor",
            _ when name.StartsWith("Audio", StringComparison.Ordinal) || module.StartsWith("Audio", StringComparison.Ordinal) => "Sound",
            _ when module.StartsWith("Physics", StringComparison.Ordinal) || name.Contains("Collider", StringComparison.Ordinal) => "Physics",
            _ when module.StartsWith("UI", StringComparison.Ordinal) => "UI",
            _ when module.StartsWith("Scripting", StringComparison.Ordinal) => "Scripting",
            _ when module.StartsWith("Galaxy", StringComparison.Ordinal) || module.StartsWith("Discord", StringComparison.Ordinal) => "Online",
            _ when name.Contains("Animator", StringComparison.Ordinal) => "Animation",
            _ => "Rendering",
        };
    }

    /// <summary>
    /// The entries with <paramref name="text"/>, best first: names that begin with it, names with a word that does, names with
    /// it anywhere ("boxcol" finds Box Collider), then what only the description mentions. Everything, in groups, without a text.
    /// </summary>
    public static IReadOnlyList<ComponentEntry> Find(IReadOnlyList<ComponentEntry> entries, string? text)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var wanted = Plain(text ?? "");
        if (wanted.Length == 0)
        {
            return entries;
        }

        int Rank(ComponentEntry entry)
        {
            var name = Plain(entry.Name);
            return name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase) ? 0
                : entry.Name.Split(' ').Any(word => word.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)) ? 1
                : name.Contains(wanted, StringComparison.OrdinalIgnoreCase) ? 2
                : wanted.Length > 2 && entry.About.Contains(text!.Trim(), StringComparison.OrdinalIgnoreCase) ? 3
                : 4;
        }

        return [.. entries.Select(e => (Entry: e, Rank: Rank(e))).Where(e => e.Rank < 4).OrderBy(e => e.Rank).Select(e => e.Entry)];
    }

    /// <summary>A class name from what was typed ("coin counter": CoinCounter); null when none can be made of it.</summary>
    public static string? ClassName(string? typed)
    {
        var name = string.Concat((typed ?? "").Split([' ', '-', '.'], StringSplitOptions.RemoveEmptyEntries).Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
        return ScriptTemplates.IsValidName(name) ? name : null;
    }

    /// <summary>The first sentence of the summary above <paramref name="name"/>'s class in the project's own files.</summary>
    public static string OwnDoc(string name, IEnumerable<string> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        foreach (var source in sources)
        {
            var lines = source.Split('\n');
            var at = Array.FindIndex(lines, line => System.Text.RegularExpressions.Regex.IsMatch(line, $@"^\s*[^/]*\bclass\s+{System.Text.RegularExpressions.Regex.Escape(name)}\b"));
            if (at < 0)
            {
                continue;
            }

            var from = at;
            while (from > 0 && lines[from - 1].TrimStart() is var above && (above.StartsWith("///", StringComparison.Ordinal) || above.StartsWith('[')))
            {
                from--;
            }

            var text = string.Join('\n', lines[from..at].Select(l => l.TrimStart()).Where(l => l.StartsWith("///", StringComparison.Ordinal)).Select(l => l[3..]));
            try
            {
                return Sentence(XElement.Parse($"<member>{text}</member>").Element("summary"));
            }
            catch (XmlException)
            {
                return ""; // somebody is still writing it
            }
        }

        return "";
    }

    /// <summary>The first sentence of a summary as plain text.</summary>
    public static string Sentence(XElement? summary) => First(Whole(summary));

    /// <summary>A summary as plain text: its references by their last name.</summary>
    public static string Whole(XElement? summary)
    {
        if (summary is null)
        {
            return "";
        }

        static string Text(XNode node) => node switch
        {
            XText text => text.Value,
            XElement { IsEmpty: true } element when (string?)(element.Attribute("cref") ?? element.Attribute("name") ?? element.Attribute("langword")) is { } reference => reference.Split('(')[0].Split('.', ':')[^1],
            XElement element => string.Concat(element.Nodes().Select(Text)),
            _ => "",
        };
        return string.Join(' ', string.Concat(summary.Nodes().Select(Text)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string First(string whole)
    {
        var end = whole.IndexOf(". ", StringComparison.Ordinal);
        return (end < 0 ? whole : whole[..end]).TrimEnd('.');
    }

    private static string Plain(string text) => text.Replace(" ", "", StringComparison.Ordinal);

    private static string EngineDoc(Type type) => First(EngineDoc(type.Assembly.GetName().Name!, type.FullName ?? ""));

    /// <summary>The summary of a type, or of a member ("Borealise.Engine.SpriteRenderer.Size"), in the documentation the editor carries.</summary>
    public static string EngineDoc(string assembly, string name)
    {
        if (!EngineDocs.TryGetValue(assembly, out var docs))
        {
            EngineDocs[assembly] = docs = ReadEngineDocs(assembly);
        }

        return docs.GetValueOrDefault(name) ?? "";
    }

    private static Dictionary<string, string> ReadEngineDocs(string assembly)
    {
        using var stream = typeof(ComponentCatalog).Assembly.GetManifestResourceStream($"docs/{assembly}.xml");
        return stream is null
            ? []
            : XDocument.Load(stream).Descendants("member")
                .Where(m => (string?)m.Attribute("name") is ['T' or 'F' or 'P' or 'M', ':', ..])
                .GroupBy(m => ((string)m.Attribute("name")!)[2..], StringComparer.Ordinal)
                .ToDictionary(m => m.Key, m => Whole(m.First().Element("summary")), StringComparer.Ordinal);
    }
}
