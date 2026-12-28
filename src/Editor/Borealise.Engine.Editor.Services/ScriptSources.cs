// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Text.RegularExpressions;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Editor.Services;

/// <summary>A class found in the project's own C# files.</summary>
/// <param name="Id">Its namespace and name, or its <c>[ComponentId]</c>: what scenes call it.</param>
/// <param name="Line">Where it begins, counted from 1.</param>
public sealed record ScriptClass(string Name, string Id, string File, int Line);

/// <summary>
/// The project's C# files, looked through as text: it also works while they do not compile, which is when somebody needs to be
/// told where a class is.
/// </summary>
public static partial class ScriptSources
{
    /// <summary>The C# files of the scripts project; empty without one.</summary>
    public static IReadOnlyList<string> Files(GameProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (project.Scripts?.Project is not { Length: > 0 } relative || Path.GetDirectoryName(project.ResolveProjectFile(relative)) is not { } folder || !Directory.Exists(folder))
        {
            return [];
        }

        return [.. Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(folder, f).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj")).Order(StringComparer.Ordinal)];
    }

    /// <summary>Every class in the project's files.</summary>
    public static IReadOnlyList<ScriptClass> Classes(GameProject project) => [.. Files(project).SelectMany(file => ClassesIn(File.ReadAllText(file), file))];

    /// <summary>The classes in one text. By its lines: a class name in a comment or a string does not count, a nested class counts as one of its namespace.</summary>
    public static IEnumerable<ScriptClass> ClassesIn(string text, string file)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lines = text.Split('\n');
        var (space, id) = ("", (string?)null);
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimStart();
            if (line.StartsWith('/') || line.StartsWith('*'))
            {
                continue;
            }

            if (Namespace().Match(line) is { Success: true } named)
            {
                space = named.Groups[1].Value;
            }

            if (Id().Match(line) is { Success: true } given)
            {
                id = given.Groups[1].Value;
            }

            if (Class().Match(line) is { Success: true } found)
            {
                var name = found.Groups[1].Value;
                yield return new ScriptClass(name, id ?? (space.Length > 0 ? $"{space}.{name}" : name), file, i + 1);
                id = null;
            }
        }
    }

    [GeneratedRegex(@"^namespace\s+([\w.]+)")]
    private static partial Regex Namespace();

    [GeneratedRegex(@"\[ComponentId\(""([^""]+)""\)\]")]
    private static partial Regex Id();

    [GeneratedRegex(@"^(?:\[[^\]]*\]\s*)*(?:(?:public|internal|private|protected|sealed|abstract|partial|static|file|unsafe)\s+)*class\s+(\w+)")]
    private static partial Regex Class();
}
