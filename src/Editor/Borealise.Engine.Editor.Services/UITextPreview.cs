// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Text;

namespace Borealise.Engine.Editor.Services;

/// <summary>Other texts in the UI Editor's preview than the layout has, to see whether they fit. Nothing of it is saved.</summary>
public static class UITextPreview
{
    public const string AsTheyAre = "Texts as they are", Longer = "40% longer", PolishLetters = "Polish letters";
    private const string Plain = "acelnoszACELNOSZ", Marked = "ąćęłńóśżĄĆĘŁŃÓŚŻ";

    /// <param name="table">The rows of the game's translations (<see cref="Language.ReadTable"/>); the first names the languages.</param>
    public static IReadOnlyList<string> Names(IReadOnlyList<IReadOnlyList<string>> table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return [AsTheyAre, Longer, PolishLetters, .. table.Count > 0 ? table[0].Skip(1) : []];
    }

    /// <summary>What a choice makes of a text; null: nothing.</summary>
    public static Func<string, string>? For(string name, IReadOnlyList<IReadOnlyList<string>> table)
    {
        ArgumentNullException.ThrowIfNull(table);
        switch (name)
        {
            case AsTheyAre:
                return null;
            case Longer:
                return Lengthen;
            case PolishLetters:
                return WithMarks;
            default:
                var column = table.Count > 0 ? table[0].ToList().FindIndex(l => l.Equals(name, StringComparison.OrdinalIgnoreCase)) : -1;
                if (column <= 0)
                {
                    return null;
                }

                var said = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var row in table.Skip(1).Where(r => r.Count > column && r[column].Length > 0))
                {
                    said[row[0]] = row[column];
                }

                return text => said.GetValueOrDefault(text, text);
        }
    }

    /// <summary>German and Polish are often that much longer than English. The text goes on with its own letters.</summary>
    private static string Lengthen(string text)
    {
        var read = UI.RichText.Parse(text).Copied; // marks are not read
        if (!read.Any(char.IsLetter))
        {
            return text; // an icon, a number
        }

        var letters = new string([.. read.Where(c => char.IsLetter(c) || c == ' ')]).Trim();
        var more = (int)Math.Ceiling(read.Length * 0.4);
        var longer = new StringBuilder(text).Append(' ');
        for (var i = 0; i < more - 1; i++)
        {
            longer.Append(letters[i % letters.Length]);
        }

        return longer.ToString();
    }

    private static string WithMarks(string text)
    {
        var letters = text.ToCharArray();
        var inside = 0; // a mark or a value: [b], {0}
        for (var i = 0; i < letters.Length; i++)
        {
            inside += letters[i] is '[' or '{' ? 1 : letters[i] is ']' or '}' && inside > 0 ? -1 : 0;
            if (inside == 0 && Plain.IndexOf(letters[i], StringComparison.Ordinal) is >= 0 and var at)
            {
                letters[i] = Marked[at];
            }
        }

        return new string(letters);
    }
}
