// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Text;
using System.Text.RegularExpressions;
using Borealise.Engine.Runtime;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Build;

/// <summary>What <see cref="TextTable.Update"/> found.</summary>
/// <param name="Missing">Each language besides the game's own, and how many texts it lacks.</param>
/// <param name="Wrong">The translations whose braces are broken or ask for a value the text does not have ("{1}" for "{0} coins"): the game shows the text instead.</param>
/// <param name="OtherMarks">The translations that do not have the same marks as the text (<c>[b]</c>, <c>[icon=coin]</c>).</param>
public sealed record TextTableResult(string File, int Texts, int New, int Unused, IReadOnlyList<(string Language, int Missing)> Missing, IReadOnlyList<(string Language, string Text)> Wrong,
    IReadOnlyList<(string Language, string Text)> OtherMarks);

/// <summary>
/// Collects what a game says and writes into the table of its translations, <c>Assets/Texts.csv</c> (see <see cref="Language"/>): conversations,
/// UI layouts, cutscenes, and the texts in scripts that look like something to read. What is translated already stays, new texts come at the
/// end, and nothing is ever taken out.
/// </summary>
public static partial class TextTable
{
    /// <param name="languages">The game's own language and the ones to translate to; those the table has already need not be named.</param>
    public static TextTableResult Update(GameProject project, IReadOnlyList<string> languages)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(languages);
        if (languages.FirstOrDefault(l => !LanguageName().IsMatch(l)) is { } wrong)
        {
            throw new ArgumentException($"'{wrong}' is not a language's short name. Write: en, pl, pt-BR.", nameof(languages));
        }

        var file = Directory.EnumerateFiles(project.AssetsDirectory, Language.FileName, SearchOption.AllDirectories).Order(StringComparer.Ordinal).FirstOrDefault() ?? Path.Combine(project.AssetsDirectory, Language.FileName);
        var rows = File.Exists(file) ? Language.ReadTable(File.ReadAllText(file)).Select(r => r.ToList()).ToList() : [];
        if (rows.Count == 0)
        {
            rows.Add([languages.Count > 0 ? languages[0] : "en"]);
        }

        var head = rows[0];
        head.AddRange(languages.Where(l => !head.Contains(l, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        var known = rows.Skip(1).Select(r => r[0]).ToHashSet(StringComparer.Ordinal);
        var found = Collect(project).Distinct(StringComparer.Ordinal).ToList();
        if (head.Count > 1 && known.Add("language name"))
        {
            rows.Insert(1, ["language name"]);
        }

        var added = found.Where(known.Add).ToList();
        rows.AddRange(added.Select(t => new List<string> { t }));
        foreach (var row in rows)
        {
            while (row.Count < head.Count)
            {
                row.Add("");
            }
        }

        File.WriteAllText(file, Language.WriteTable(rows), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)); // Excel takes it for something else without the mark
        var texts = rows.Skip(1).Where(r => r[0] != "language name").ToList();
        return new TextTableResult(Path.GetRelativePath(project.RootDirectory, file).Replace('\\', '/'), texts.Count, added.Count, texts.Count(r => !found.Contains(r[0])),
            [.. head.Skip(1).Select((l, i) => (l, texts.Count(r => r[i + 1].Length == 0)))],
            [.. texts.Where(r => Values(r[0]) > 0).SelectMany(r => head.Skip(1).Select((l, i) => (l, r[0], Said: r[i + 1]))).Where(t => t.Said.Length > 0 && (Values(t.Said) is not { } count || count > Values(t.Item2))).Select(t => (t.l, t.Item2))],
            [.. texts.SelectMany(r => head.Skip(1).Select((l, i) => (Language: l, Text: r[0], Said: r[i + 1]))).Where(t => t.Said.Length > 0 && !UI.RichText.Marks(t.Text).SequenceEqual(UI.RichText.Marks(t.Said))).Select(t => (t.Language, t.Text))]);
    }

    /// <summary>How many values a text with {0}, {1} in it needs; null when its braces are not that.</summary>
    private static int? Values(string text)
    {
        try
        {
            return CompositeFormat.Parse(text).MinimumArgumentCount;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Everything there is to translate, in the order of the files.</summary>
    public static IEnumerable<string> Collect(GameProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        foreach (var file in Directory.EnumerateFiles(project.AssetsDirectory, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var texts = Path.GetExtension(file).ToUpperInvariant() switch
            {
                ".TXT" => InConversation(File.ReadAllText(file)),
                ".BRLSUI" => InJson(file, p => p.Name is "text" or "placeholder" && p.Parent?.Parent is not JProperty { Name: "bind" }),
                ".BRLS" or ".BRLSPREFAB" => InJson(file, p => p.Name == "goOnText" || (p.Name == "text" && p.Parent?["action"]?.ToString().Equals("say", StringComparison.OrdinalIgnoreCase) == true)),
                _ => [],
            };
            foreach (var text in texts.Where(t => t.Any(char.IsLetter)))
            {
                yield return text;
            }
        }

        if (project.Scripts?.Project is not { Length: > 0 } scripts || Path.GetDirectoryName(Path.Combine(project.RootDirectory, scripts)) is not { } folder || !Directory.Exists(folder))
        {
            yield break;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).Where(f => !Path.GetRelativePath(folder, f).Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")).Order(StringComparer.Ordinal))
        {
            foreach (var text in InScript(File.ReadAllText(file)))
            {
                yield return text;
            }
        }
    }

    /// <summary>A text file is a conversation when somebody speaks in it and every line means something.</summary>
    private static List<string> InConversation(string text)
    {
        return !Conversation.IsConversation(text) ? []
            : [.. text.Split('\n').Where(l => !Conversation.IsPart(l.Trim())).Select(ConversationLine.Read).SelectMany(l => l.Kind switch
            {
                ConversationLineKind.Says => new[] { l.Who, l.Text },
                ConversationLineKind.Answer => [l.Text],
                _ => [],
            })];
    }

    private static List<string> InJson(string file, Func<JProperty, bool> wanted)
    {
        try
        {
            using var reader = new JsonTextReader(new StreamReader(file)) { DateParseHandling = DateParseHandling.None };
            return [.. JToken.ReadFrom(reader).SelectTokens("$..*").Select(t => t.Parent).OfType<JProperty>().Where(p => p.Value.Type == JTokenType.String && wanted(p)).Select(p => (string)p.Value!)];
        }
        catch (JsonException)
        {
            return []; // the build says what is wrong with it
        }
    }

    private static IEnumerable<string> InScript(string code)
    {
        foreach (var line in code.Split('\n').Select(l => l.Trim()).Where(l => !l.StartsWith("//", StringComparison.Ordinal) && !l.StartsWith('[') && !ForAuthors().IsMatch(l)))
        {
            foreach (Match text in Literal().Matches(line))
            {
                var said = Regex.Unescape(text.Groups["text"].Value);
                var before = line[..text.Index];
                if (said.Any(char.IsLetter) && (Shown().IsMatch(before) || (said.Contains(' ', StringComparison.Ordinal) && char.IsUpper(said[0]))))
                {
                    yield return said;
                }
            }
        }
    }

    [GeneratedRegex("^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})?$")]
    private static partial Regex LanguageName();

    /// <summary>A plain text in quotes; not one with values in it ($"..."), which has to become <c>Language.Text("{0} ...", value)</c>.</summary>
    [GeneratedRegex("""(?<![$@"\\])"(?<text>(?:[^"\\]|\\[nt"\\'])+)"(?!")""")]
    private static partial Regex Literal();

    [GeneratedRegex("""(\bV\.[A-Z]\w*\((\s*|.*,\s*)|\bLanguage\.Text\(|\.(Text|Placeholder|Title)\s*=\s*|\.Text\()$""")]
    private static partial Regex Shown();

    [GeneratedRegex(@"\b(throw|Log|Logger|Warn|Exception|Debug)\b")]
    private static partial Regex ForAuthors();
}
