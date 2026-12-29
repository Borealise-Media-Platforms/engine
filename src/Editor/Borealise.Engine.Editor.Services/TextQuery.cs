// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Editor.Services;

/// <summary>What to look for in a text, and how.</summary>
public sealed record TextQuery(string What, bool MatchCase = false, bool WholeWord = false)
{
    /// <summary>Where it is in <paramref name="text"/>, one after another; they do not overlap.</summary>
    public IReadOnlyList<int> In(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<int> found = [];
        var how = MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        for (var at = 0; What.Length > 0 && (at = text.IndexOf(What, at, how)) >= 0;)
        {
            if (WholeWord && !IsWhole(text, at))
            {
                at++;
                continue;
            }

            found.Add(at);
            at += What.Length;
        }

        return found;
    }

    /// <summary>The text with every match replaced, and how many there were.</summary>
    public (string Text, int Count) Replace(string text, string with)
    {
        ArgumentNullException.ThrowIfNull(with);
        var (found, made, from) = (In(text), new System.Text.StringBuilder(), 0);
        foreach (var at in found)
        {
            made.Append(text, from, at - from).Append(with);
            from = at + What.Length;
        }

        return (made.Append(text, from, text.Length - from).ToString(), found.Count);
    }

    /// <summary>Which of the matches comes next from a place in the text, or before it; around the end when there is none. -1 without matches.</summary>
    /// <param name="found">What <see cref="In"/> gave.</param>
    /// <param name="at">Forwards the first match at or after it counts, backwards the last one before it.</param>
    public static int Next(IReadOnlyList<int> found, int at, bool backwards)
    {
        ArgumentNullException.ThrowIfNull(found);
        if (found.Count == 0)
        {
            return -1;
        }

        var after = 0;
        while (after < found.Count && found[after] < at)
        {
            after++;
        }

        return backwards ? (after > 0 ? after - 1 : found.Count - 1) : after < found.Count ? after : 0;
    }

    /// <summary>An end of the match that is a letter must not have another one beside it; one that is a sign may.</summary>
    private bool IsWhole(string text, int at)
    {
        static bool Letter(char c) => char.IsLetterOrDigit(c) || c == '_';
        var end = at + What.Length;
        return !(at > 0 && Letter(What[0]) && Letter(text[at - 1])) && !(end < text.Length && Letter(What[^1]) && Letter(text[end]));
    }
}
