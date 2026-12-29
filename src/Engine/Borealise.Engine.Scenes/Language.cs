// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Buffers;
using System.Globalization;
using System.Text;

namespace Borealise.Engine;

/// <summary>
/// The game in several languages. Write the game in yours. The translations are in a table, <c>Assets/Texts.csv</c>, which any spreadsheet opens:
/// the first row names the languages (<c>en,pl,de</c>), the first column is what the game says, the others say it in their language. Everything
/// the UI writes and everybody says in a <see cref="Conversation"/> is looked up in it; a text that is not there stays as it is.
/// <code>
/// Language.Current = "pl";                        // remembered for the next time
/// label.Text = Language.Text("{0} coins", coins); // a text with something in it
/// </code>
/// </summary>
public static class Language
{
    /// <summary>The file with the translations, in any folder of Assets. Several are taken together.</summary>
    public const string FileName = "Texts.csv";

    private const string Kept = "borealise.language";
    private static readonly Dictionary<string, Dictionary<string, string>> Tables = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<string> Names = [];
    private static readonly SearchValues<char> Special = SearchValues.Create("\",;\t\r\n");
    private static Dictionary<string, string>? _table;
    private static string _current = "";
    private static readonly HashSet<string> Told = []; // translations the log has named

    // written here because a game in the browser has no list of cultures
    private static readonly Dictionary<string, string> OwnNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = "English", ["pl"] = "Polski", ["de"] = "Deutsch", ["fr"] = "Français", ["es"] = "Español", ["it"] = "Italiano", ["pt"] = "Português", ["nl"] = "Nederlands",
        ["cs"] = "Čeština", ["sk"] = "Slovenčina", ["uk"] = "Українська", ["ru"] = "Русский", ["sv"] = "Svenska", ["nb"] = "Norsk", ["da"] = "Dansk", ["fi"] = "Suomi",
        ["hu"] = "Magyar", ["ro"] = "Română", ["tr"] = "Türkçe", ["ja"] = "日本語", ["ko"] = "한국어", ["zh"] = "中文",
    };

    /// <summary>The languages of the game as they are named in the table's first row; the one it is written in first. Empty without a table.</summary>
    public static IReadOnlyList<string> All => Names;

    /// <summary>The language now. At first the one the player's device speaks, if the game does; else the game's own.</summary>
    /// <exception cref="ArgumentException">The game does not have the language.</exception>
    public static string Current
    {
        get => _current;
        set
        {
            var name = Names.Find(n => n.Equals(value, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"The game has no language '{value}'. It has: {string.Join(", ", Names)}.", nameof(value));
            Save.Set(Kept, name);
            Use(name);
        }
    }

    /// <summary>Goes up when texts may have changed: whoever keeps a translated text asks for it again.</summary>
    public static int Version { get; private set; }

    /// <summary>The language of the player's device ("pl", "pt-BR"). Hosts whose system does not tell .NET set it.</summary>
    public static string Device { get; set; } = CultureInfo.CurrentUICulture.Name;

    /// <summary>What is said in the current language.</summary>
    public static string Text(string text) => text is { Length: > 0 } && _table is { } table && table.TryGetValue(text, out var said) ? said : text;

    /// <summary>The same with {0}, {1} in it: <c>Text("{0} coins", 3)</c>. The table has the text with its braces. A translation with wrong braces is
    /// named in the log, and the game says it in its own language.</summary>
    public static string Text(string text, params object?[] with)
    {
        var said = Text(text);
        try
        {
            return string.Format(CultureInfo.InvariantCulture, said, with);
        }
        catch (FormatException) when (said != text)
        {
            if (Told.Add($"{_current}\n{text}"))
            {
                GameLog.For(typeof(Language)).Warn($"The {_current} translation \"{said}\" of \"{text}\" has wrong braces: it can have only the ones of the text, such as {{0}}.");
            }

            return string.Format(CultureInfo.InvariantCulture, text, with);
        }
    }

    /// <summary>A language as its speakers call it: the table's row <c>language name</c>, or the name it is known by.</summary>
    public static string NameOf(string language) => Tables.TryGetValue(language, out var table) && table.TryGetValue("language name", out var name) ? name : OwnNames.GetValueOrDefault(Short(language), language);

    /// <summary>For hosts: the game's tables. Forgets the ones before, and takes up the language the player chose last time.</summary>
    /// <returns>What is wrong with them, for the log.</returns>
    public static IReadOnlyList<string> Load(IEnumerable<(string File, string Text)> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        Tables.Clear();
        Told.Clear();
        Names.Clear();
        var wrong = new List<string>();
        foreach (var (file, text) in tables)
        {
            var rows = ReadTable(text);
            if (rows.Count == 0 || rows[0].Any(string.IsNullOrWhiteSpace) || rows[0].Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows[0].Count)
            {
                wrong.Add($"{file}: the first row has to name the languages, each once: en,pl,de.");
                continue;
            }

            if (Names.Count > 0 && !Names[0].Equals(rows[0][0], StringComparison.OrdinalIgnoreCase))
            {
                wrong.Add($"{file}: its first language is {rows[0][0]}, but the game's is {Names[0]}.");
                continue;
            }

            foreach (var name in rows[0].Where(n => !Names.Contains(n, StringComparer.OrdinalIgnoreCase)))
            {
                Names.Add(name);
                Tables[name] = new Dictionary<string, string>(StringComparer.Ordinal);
            }

            foreach (var row in rows.Skip(1))
            {
                for (var i = 1; i < Math.Min(row.Count, rows[0].Count); i++) // the first column is the text itself
                {
                    if (row[0].Length > 0 && row[i].Length > 0)
                    {
                        Tables[rows[0][i]][row[0]] = row[i];
                    }
                }
            }
        }

        var before = Save.Get(Kept, "");
        Use(Names.Find(n => n.Equals(before, StringComparison.OrdinalIgnoreCase)) ?? Closest(Device) ?? Names.FirstOrDefault() ?? "");
        return wrong;
    }

    /// <summary>The rows of a CSV file. Cells are parted by commas, semicolons or tabs, whichever the first row has: spreadsheets write all three.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> ReadTable(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        text = text.TrimStart('\uFEFF');
        var head = text.AsSpan(0, text.IndexOf('\n') is >= 0 and var end ? end : text.Length);
        var (commas, semicolons, tabs) = (head.Count(','), head.Count(';'), head.Count('\t'));
        var between = tabs > Math.Max(commas, semicolons) ? '\t' : semicolons > commas ? ';' : ',';
        var (rows, row, cell, quoted) = (new List<IReadOnlyList<string>>(), new List<string>(), new StringBuilder(), false);
        void EndRow()
        {
            row.Add(cell.ToString());
            cell.Clear();
            if (row.Any(c => c.Length > 0))
            {
                rows.Add(rows.Count == 0 ? [.. row.Select(c => c.Trim())] : [.. row]);
            }

            row.Clear();
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"')
                {
                    cell.Append(c);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append(text[++i]);
                }
                else
                {
                    quoted = false;
                }
            }
            else if (c == '"' && cell.Length == 0)
            {
                quoted = true;
            }
            else if (c == between)
            {
                row.Add(cell.ToString());
                cell.Clear();
            }
            else if (c == '\n')
            {
                EndRow();
            }
            else if (c != '\r')
            {
                cell.Append(c);
            }
        }

        EndRow();
        return rows;
    }

    /// <summary>A CSV file with these rows, parted by commas.</summary>
    public static string WriteTable(IEnumerable<IReadOnlyList<string>> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var text = new StringBuilder();
        foreach (var row in rows)
        {
            text.AppendJoin(',', row.Select(c => c.AsSpan().ContainsAny(Special) || c != c.Trim() ? $"\"{c.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : c)).Append('\n');
        }

        return text.ToString();
    }

    private static string? Closest(string device)
    {
        return Names.Find(n => n.Equals(device.Replace('_', '-'), StringComparison.OrdinalIgnoreCase)) ?? Names.Find(n => Short(n).Equals(Short(device), StringComparison.OrdinalIgnoreCase));
    }

    private static void Use(string name)
    {
        (_current, _table) = (name, Tables.GetValueOrDefault(name) is { Count: > 0 } table ? table : null);
        Version++;
        Application.RequestFrame();
    }

    private static string Short(string name) => name.Split('-', '_')[0];
}
