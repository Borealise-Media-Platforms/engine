using Borealise.Engine;

namespace {{Identifier}};

/// <summary>
/// A conversation, read from a text file in Assets/Dialogs. One line, one thing:
/// <code>
/// // a note for yourself
/// [not met_elder] -> hello            a line in [ ] counts only when that is true (Story.Is)
/// Elder: Good to see you again.       somebody says something
/// * Who are you? -> who               an answer to choose, and the part it leads to
/// * Bye. -> end
///
/// == hello                            a part. It ends where the next one begins
/// Elder: Are you awake at last?
/// set met_elder                       remember it. Also: set name 3
/// give mushroom 2                     and: take mushroom 2
/// -> who                              go on in another part; "end" ends the conversation
/// </code>
/// {tag} in the file is the Tag of the object it is about, so that one file does for every mushroom.
/// </summary>
public sealed class Dialog
{
    private readonly List<string> _lines;
    private readonly string _file;
    private int _at;

    public Dialog(string text, string file, string part, string tag)
    {
        _file = file;
        _lines = [.. text.Replace("{tag}", tag).Split('\n').Select(l => l.Trim())];
        if (part.Length > 0)
        {
            GoTo(part);
        }

        Next();
    }

    public string Speaker { get; private set; } = "";

    public string Text { get; private set; } = "";

    /// <summary>What can be answered now, and where each answer leads. Empty: just go on.</summary>
    public List<(string Text, string Part)> Answers { get; } = [];

    public bool Over { get; private set; }

    public void Answer(int index)
    {
        GoTo(Answers[index].Part);
        Next();
    }

    /// <summary>Goes on to the next thing somebody says, doing what stands between.</summary>
    public void Next()
    {
        Answers.Clear();
        while (!Over)
        {
            if (_at >= _lines.Count || _lines[_at].StartsWith("==", StringComparison.Ordinal))
            {
                Over = true;
                return;
            }

            if (Read(_lines[_at++]) is not { } line)
            {
                continue;
            }

            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (line.StartsWith("->", StringComparison.Ordinal))
            {
                GoTo(line[2..].Trim());
            }
            else if (words[0] is "set" or "give" or "take" && words.Length is 2 or 3)
            {
                var name = words[1];
                var number = words.Length == 3 && int.TryParse(words[2], out var written) ? written : 1;
                Story.Set(name, words[0] switch { "set" => number, "give" => Story.Get(name) + number, _ => Math.Max(0, Story.Get(name) - number) });
            }
            else if (line.IndexOf(':') is > 0 and var colon)
            {
                (Speaker, Text) = (line[..colon].Trim(), line[(colon + 1)..].Trim());
                ReadAnswers();
                return;
            }
            else
            {
                Wrong(_at, $"'{line}' is nothing a conversation knows");
            }
        }
    }

    private void ReadAnswers()
    {
        for (; _at < _lines.Count; _at++)
        {
            var line = Read(_lines[_at]);
            if (line is null)
            {
                continue; // a note, an empty line, or an answer for another time
            }

            if (!line.StartsWith('*'))
            {
                return;
            }

            var arrow = line.LastIndexOf("->", StringComparison.Ordinal);
            if (arrow < 0)
            {
                Wrong(_at + 1, "an answer needs -> and the part it leads to");
                continue;
            }

            Answers.Add((line[1..arrow].Trim(), line[(arrow + 2)..].Trim()));
        }
    }

    /// <summary>The line without its condition; null for one that does not count now.</summary>
    private string? Read(string line)
    {
        if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }

        if (line[0] != '[' || line.IndexOf(']') is not (> 0 and var end))
        {
            return line;
        }

        try
        {
            return Story.Is(line[1..end]) ? line[(end + 1)..].Trim() : null;
        }
        catch (FormatException ex)
        {
            Wrong(_lines.IndexOf(line) + 1, ex.Message);
            return null;
        }
    }

    private void GoTo(string part)
    {
        if (part == "end")
        {
            Over = true;
            return;
        }

        var found = _lines.FindIndex(l => l.StartsWith("==", StringComparison.Ordinal) && l.Trim('=', ' ') == part);
        if (found < 0)
        {
            Wrong(_at, $"there is no part '{part}'");
            Over = true;
            return;
        }

        _at = found + 1;
    }

    private void Wrong(int line, string what) => GameLog.For<Dialog>().Warn($"{_file}, line {line}: {what}.");
}
