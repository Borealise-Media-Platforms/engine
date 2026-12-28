// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>What a field's author wrote above it, for its tooltip: from the engine's documentation the editor carries, or the project's own files.</summary>
internal static class MemberDocs
{
    /// <summary>The whole summary; empty when nobody wrote one.</summary>
    public static string Of(InspectableMember member, Func<IEnumerable<string>> sources)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(sources);
        if (member.Owner is not { FullName: { } owner } type)
        {
            return "";
        }

        return ComponentCatalog.GroupOf(type) == ComponentCatalog.OwnGroup
            ? InSource(type.Name, member.Name, sources())
            : ComponentCatalog.EngineDoc(type.Assembly.GetName().Name!, $"{owner.Replace('+', '.')}.{member.Name}");
    }

    /// <summary>The summary above a member in the file with its class.</summary>
    public static string InSource(string owner, string member, IEnumerable<string> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        foreach (var source in sources)
        {
            var lines = source.Split('\n');
            var from = Array.FindIndex(lines, l => Regex.IsMatch(l, $@"^\s*[^/]*\b(class|struct|record)\s+{Regex.Escape(owner)}\b"));
            if (from < 0)
            {
                continue;
            }

            var at = Array.FindIndex(lines, from, l => Regex.IsMatch(l, $@"^\s*[^/(]*\b{Regex.Escape(member)}\s*(=|;|,|\{{|$)"));
            if (at >= 0)
            {
                return Summary(lines, at);
            }
        }

        return "";
    }

    /// <summary>The <c>///</c> lines right above line <paramref name="at"/> (over its attributes), as plain text.</summary>
    private static string Summary(string[] lines, int at)
    {
        var from = at;
        while (from > 0 && lines[from - 1].TrimStart() is var above && (above.StartsWith("///", StringComparison.Ordinal) || above.StartsWith('[')))
        {
            from--;
        }

        var text = string.Join('\n', lines[from..at].Select(l => l.TrimStart()).Where(l => l.StartsWith("///", StringComparison.Ordinal)).Select(l => l[3..]));
        try
        {
            return ComponentCatalog.Whole(XElement.Parse($"<member>{text}</member>").Element("summary"));
        }
        catch (XmlException)
        {
            return ""; // somebody is still writing it
        }
    }
}
