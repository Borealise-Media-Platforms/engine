// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Editor.Services;

/// <summary>What a few typed letters mean among many names (Ctrl+K): beginnings, first letters ("rb2" is Rigidbody 2D), words in any order and one wrong letter.</summary>
public static class CommandSearch
{
    /// <summary>The items that fit, best first; those as good as each other keep their order. An empty text finds nothing.</summary>
    public static IReadOnlyList<T> Find<T>(IEnumerable<T> items, string? typed, Func<T, string> name, Func<T, string> place, int most)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(place);
        return [.. items.Select(i => (Item: i, Name: name(i), Rank: Rank(typed, name(i), place(i)))).Where(i => i.Rank is not null).OrderBy(i => i.Rank).ThenBy(i => Plain(i.Name).Length).Take(most).Select(i => i.Item)];
    }

    /// <summary>How well a name fits, 0 the best; null when it does not.</summary>
    /// <param name="place">Where it is, such as its menu: its words count too, but less.</param>
    public static int? Rank(string? typed, string name, string place = "")
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(place);
        var wanted = Plain(typed ?? "");
        if (wanted.Length == 0)
        {
            return null;
        }

        var plain = Plain(name);
        if (plain.StartsWith(wanted, StringComparison.Ordinal))
        {
            return plain.Length == wanted.Length ? 0 : 1;
        }

        var words = Words(name);
        var asked = Whole(typed!);
        if (words.Any(w => w.StartsWith(wanted, StringComparison.Ordinal)))
        {
            return 2;
        }

        if (asked.All(a => Begins(name, a)))
        {
            return 3;
        }

        if (plain.Contains(wanted, StringComparison.Ordinal))
        {
            return 4;
        }

        if (wanted.Length > 1 && Letters(words, wanted))
        {
            return 5;
        }

        if (asked.All(a => Begins(name, a) || Begins(place, a)))
        {
            return 6;
        }

        return wanted.Length > 3 && (NearlyBegins(plain, wanted) || words.Any(w => NearlyBegins(w, wanted))) ? 7 : null;
    }

    /// <summary>The typed letters are taken from the words in turn, each word from its beginning on: "rb2", "boxco".</summary>
    private static bool Letters(string[] words, string wanted)
    {
        bool From(int word, int at)
        {
            if (at == wanted.Length)
            {
                return true;
            }

            for (var w = word; w < words.Length; w++)
            {
                if (words[w][0] != wanted[at])
                {
                    continue;
                }

                // The first letter, then any later ones of the word in their order ("rb": r-igid-b-ody).
                var taken = at + 1;
                if (From(w + 1, taken))
                {
                    return true;
                }

                foreach (var letter in words[w].AsSpan(1))
                {
                    if (taken < wanted.Length && letter == wanted[taken])
                    {
                        taken++;
                        if (From(w + 1, taken))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        return From(0, 0);
    }

    /// <summary>One letter is wrong, missing, too many, or two are swapped.</summary>
    private static bool NearlyBegins(string word, string wanted)
    {
        var at = 0;
        while (at < word.Length && at < wanted.Length && word[at] == wanted[at])
        {
            at++;
        }

        if (at == 0 || at == word.Length)
        {
            return at == word.Length && wanted.Length == at + 1;
        }

        bool Rest(int inWord, int inWanted) => inWanted >= wanted.Length || (inWord <= word.Length && word.AsSpan(inWord).StartsWith(wanted.AsSpan(inWanted), StringComparison.Ordinal));
        return Rest(at + 1, at + 1) || Rest(at + 1, at) || Rest(at, at + 1)
            || (at + 1 < wanted.Length && at + 1 < word.Length && word[at] == wanted[at + 1] && word[at + 1] == wanted[at] && Rest(at + 2, at + 2));
    }

    /// <summary>One of its words begins so; GameObject is one word and two.</summary>
    private static bool Begins(string text, string letters) => Words(text).Concat(Whole(text)).Any(w => w.StartsWith(letters, StringComparison.Ordinal));

    private static string[] Whole(string text) => string.Concat(text.Select(c => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ')).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static string[] Words(string text)
    {
        var words = new List<string>();
        var from = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var letter = i < text.Length && char.IsLetterOrDigit(text[i]);
            if (from >= 0 && (!letter || (char.IsUpper(text[i]) && char.IsLower(text[i - 1]))))
            {
                words.Add(text[from..i].ToLowerInvariant());
                from = -1;
            }

            if (letter && from < 0)
            {
                from = i;
            }
        }

        return [.. words];
    }

    private static string Plain(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();
}
