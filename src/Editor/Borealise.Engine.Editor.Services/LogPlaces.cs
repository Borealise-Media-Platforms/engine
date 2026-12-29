// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using System.Text.RegularExpressions;
using Borealise.Engine.Core.Logging;

namespace Borealise.Engine.Editor.Services;

/// <summary>A line of a file a log message is about.</summary>
public sealed record LogPlace(string File, int Line);

/// <summary>
/// Finds the files and lines a log message is about: the stack of its exception, a place written in its text (a compiler's
/// message, a mission script's call stack) and where it was logged. The project's own files come first: an error thrown deep in
/// the engine is about the script that called it.
/// </summary>
public static partial class LogPlaces
{
    /// <param name="assetFile">The full path of an asset; null when there is none with that id.</param>
    public static IReadOnlyList<LogPlace> Of(LogEntry entry, string projectRoot, Func<Guid, string?> assetFile)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(projectRoot);
        ArgumentNullException.ThrowIfNull(assetFile);
        var found = new List<LogPlace>();
        if (entry.Exception is { } exception)
        {
            Add(StackLine().Matches(exception.ToString()));
        }

        Add(AtLine().Matches(entry.Message));
        Add(InStack().Matches(entry.Message));
        if (entry.Source is { File: { Length: > 0 } file, Line: > 0 } source)
        {
            Take(file, source.Line);
        }

        var root = Path.GetFullPath(projectRoot);
        return [.. found.Distinct().OrderBy(p => !p.File.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))]; // a stable sort

        void Add(MatchCollection matches)
        {
            foreach (var match in matches.Cast<Match>())
            {
                if (int.TryParse(match.Groups["line"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var line))
                {
                    Take(match.Groups["file"].Value.Trim(), line);
                }
            }
        }

        void Take(string named, int line)
        {
            if (Full(named) is { } full)
            {
                found.Add(new LogPlace(full, Math.Max(1, line)));
            }
        }

        string? Full(string named)
        {
            if (named.StartsWith("asset:", StringComparison.Ordinal))
            {
                return Guid.TryParse(named["asset:".Length..], out var asset) && assetFile(asset) is { } path && File.Exists(path) ? Path.GetFullPath(path) : null;
            }

            if (named.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                return null;
            }

            return new[] { named, Path.Combine(projectRoot, named), Path.Combine(projectRoot, "Assets", named) }
                .Where(p => Path.IsPathRooted(p) && File.Exists(p)).Select(Path.GetFullPath).FirstOrDefault();
        }
    }

    /// <summary>"   at Game.Player.Update() in /home/me/Game/Scripts/Player.cs:line 12".</summary>
    [GeneratedRegex(@" in (?<file>[^\r\n]+):line (?<line>\d+)")]
    private static partial Regex StackLine();

    /// <summary>"/home/me/Game/Scripts/Player.cs(12,5): Error CS1002: ; expected".</summary>
    [GeneratedRegex(@"^(?<file>[^\r\n]+?)\((?<line>\d+),\d+\):", RegexOptions.Multiline)]
    private static partial Regex AtLine();

    /// <summary>"  at Guard.patrol (asset:...:12)", a frame of a mission script.</summary>
    [GeneratedRegex(@"^\s+at [^\r\n]*\((?<file>[^()\r\n]+):(?<line>\d+)\)", RegexOptions.Multiline)]
    private static partial Regex InStack();
}
