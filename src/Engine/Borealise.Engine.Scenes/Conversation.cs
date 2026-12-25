// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Globalization;

namespace Borealise.Engine;

/// <summary>What a line of a conversation is.</summary>
public enum ConversationLineKind
{
    /// <summary>Nothing, or a note for the author.</summary>
    Note,
    Says,
    Answer,
    GoTo,
    Set,
    Give,
    Take,

    /// <summary>Not written like anything a conversation knows.</summary>
    Wrong,
}

/// <summary>A line of a conversation as it was written, and what it means.</summary>
/// <param name="Condition">Counts only when this is true (<see cref="Story.Is"/>); empty for always.</param>
/// <param name="Who">Who speaks, or the name that is set, given or taken.</param>
/// <param name="Text">What is said or answered, or why the line is wrong.</param>
/// <param name="To">The part an answer or an arrow leads to.</param>
public readonly record struct ConversationLine(ConversationLineKind Kind, string Condition = "", string Who = "", string Text = "", string To = "", int Number = 1)
{
    public static ConversationLine Read(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        line = line.Trim();
        if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal))
        {
            return new ConversationLine(ConversationLineKind.Note, Text: line);
        }

        var condition = "";
        if (line[0] == '[' && line.IndexOf(']', StringComparison.Ordinal) is > 0 and var end)
        {
            (condition, line) = (line[1..end].Trim(), line[(end + 1)..].Trim());
            try
            {
                Story.Is(condition);
            }
            catch (FormatException ex)
            {
                return new ConversationLine(ConversationLineKind.Wrong, condition, Text: ex.Message);
            }
        }

        if (line.StartsWith("->", StringComparison.Ordinal))
        {
            return new ConversationLine(ConversationLineKind.GoTo, condition, To: line[2..].Trim());
        }

        if (line.StartsWith('*'))
        {
            var arrow = line.LastIndexOf("->", StringComparison.Ordinal);
            return arrow < 0 ? new ConversationLine(ConversationLineKind.Wrong, condition, Text: "an answer needs -> and the part it leads to")
                : new ConversationLine(ConversationLineKind.Answer, condition, Text: line[1..arrow].Trim(), To: line[(arrow + 2)..].Trim());
        }

        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var number = 1;
        if (words is ["set" or "give" or "take", _] || (words is ["set" or "give" or "take", _, var written] && int.TryParse(written, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number)))
        {
            return new ConversationLine(words[0] switch { "set" => ConversationLineKind.Set, "give" => ConversationLineKind.Give, _ => ConversationLineKind.Take }, condition, Who: words[1], Number: number);
        }

        return line.IndexOf(':', StringComparison.Ordinal) is > 0 and var colon ? new ConversationLine(ConversationLineKind.Says, condition, line[..colon].Trim(), line[(colon + 1)..].Trim())
            : new ConversationLine(ConversationLineKind.Wrong, condition, Text: $"'{line}' is nothing a conversation knows");
    }

    /// <summary>The line as it is written in the file.</summary>
    public override string ToString()
    {
        var number = Number == 1 ? "" : string.Create(CultureInfo.InvariantCulture, $" {Number}");
        var line = Kind switch
        {
            ConversationLineKind.Says => $"{Who}: {Text}",
            ConversationLineKind.Answer => $"* {Text} -> {To}",
            ConversationLineKind.GoTo => $"-> {To}",
            ConversationLineKind.Set => $"set {Who}{number}",
            ConversationLineKind.Give => $"give {Who}{number}",
            ConversationLineKind.Take => $"take {Who}{number}",
            _ => Text,
        };
        return Condition.Length == 0 ? line : $"[{Condition}] {line}";
    }
}

/// <summary>
/// A conversation, written in a text file. One line, one thing:
/// <code>
/// // a note for yourself
/// [not met_elder] -> hello            a line in [ ] counts only when that is true (Story.Is)
/// Elder: Good to see you again.       somebody says something
/// * Who are you? -> who               an answer to choose, and the part it leads to
/// * Bye. -> end
///
/// == hello                            a part. It ends where the next one begins
/// Elder: Are you awake at last?
/// set met_elder                       remember it in the Story. Also: set name 3
/// give mushroom 2                     and: take mushroom 2
/// -> who                              go on in another part; "end" ends the conversation
/// </code>
/// {tag} in the file is a word of the one who speaks, so that one file does for every mushroom. What is said and answered is translated
/// (<see cref="Language"/>).
/// </summary>
public sealed class Conversation
{
    private const int MostSteps = 1000;
    private readonly List<(string Written, ConversationLine Line)> _lines;
    private readonly string _file, _tag;
    private int _at;

    /// <param name="text">The text of the file.</param>
    /// <param name="file">Its name, for messages about what is wrong in it.</param>
    /// <param name="part">Where to begin; empty for the top.</param>
    /// <param name="tag">What {tag} is.</param>
    public Conversation(string text, string file = "the conversation", string part = "", string tag = "")
    {
        ArgumentNullException.ThrowIfNull(text);
        (_file, _tag) = (file, tag);
        _lines = [.. text.Split('\n').Select(l => l.Trim()).Select(l => (l, IsPart(l) ? default : ConversationLine.Read(l)))];
        if (part is { Length: > 0 })
        {
            GoTo(part);
        }

        Next();
    }

    public string Speaker { get; private set; } = "";

    public string Text { get; private set; } = "";

    /// <summary>What can be answered now, and where each answer leads. Empty: just go on.</summary>
    public IReadOnlyList<(string Text, string Part)> Answers { get; private set; } = [];

    public bool Over { get; private set; }

    /// <summary>The part it is in; empty at the top.</summary>
    public string Part { get; private set; } = "";

    /// <summary>Whether a text is a conversation: somebody speaks in it, and every line means something.</summary>
    public static bool IsConversation(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var kinds = text.Split('\n').Where(l => !IsPart(l.Trim())).Select(l => ConversationLine.Read(l).Kind).ToHashSet();
        return kinds.Contains(ConversationLineKind.Says) && !kinds.Contains(ConversationLineKind.Wrong);
    }

    /// <summary>Whether a line begins a part.</summary>
    public static bool IsPart(string line) => line is not null && line.StartsWith("==", StringComparison.Ordinal);

    public void Answer(int index)
    {
        GoTo(Answers[index].Part);
        Next();
    }

    /// <summary>Goes on to the next thing somebody says, doing what stands between.</summary>
    public void Next()
    {
        Answers = [];
        for (var steps = 0; !Over; steps++)
        {
            if (_at >= _lines.Count || IsPart(_lines[_at].Written))
            {
                Over = true;
                return;
            }

            if (steps > MostSteps)
            {
                Wrong(_at, "parts lead to each other without anybody saying anything");
                Over = true;
                return;
            }

            if (Read(_at++) is not { } line)
            {
                continue;
            }

            switch (line.Kind)
            {
                case ConversationLineKind.GoTo:
                    GoTo(line.To);
                    break;
                case ConversationLineKind.Set:
                    Story.Set(line.Who, line.Number);
                    break;
                case ConversationLineKind.Give:
                    Story.Add(line.Who, line.Number);
                    break;
                case ConversationLineKind.Take:
                    Story.Set(line.Who, Math.Max(0, Story.Get(line.Who) - line.Number));
                    break;
                case ConversationLineKind.Says:
                    (Speaker, Text) = (Said(line.Who), Said(line.Text));
                    ReadAnswers();
                    return;
                default: // an answer without a question
                    Wrong(_at - 1, "an answer has to follow what somebody says");
                    break;
            }
        }
    }

    private void ReadAnswers()
    {
        var answers = new List<(string, string)>();
        for (; _at < _lines.Count && !IsPart(_lines[_at].Written); _at++)
        {
            if (Read(_at) is not { } line)
            {
                continue; // a note, or a line for another time
            }

            if (line.Kind != ConversationLineKind.Answer)
            {
                break;
            }

            answers.Add((Said(line.Text), Tagged(line.To)));
        }

        Answers = answers;
    }

    /// <summary>The line, or null for one that does not count now.</summary>
    private ConversationLine? Read(int at)
    {
        var line = _lines[at].Line;
        switch (line.Kind)
        {
            case ConversationLineKind.Note:
                return null;
            case ConversationLineKind.Wrong:
                Wrong(at, line.Text);
                return null;
            default:
                return Story.Is(Tagged(line.Condition)) ? line with { Who = line.Kind == ConversationLineKind.Says ? line.Who : Tagged(line.Who), To = Tagged(line.To) } : null;
        }
    }

    private string Tagged(string text) => text.Replace("{tag}", _tag, StringComparison.Ordinal);

    /// <summary>Translated as it is written in the file, so that one translation does for every tag.</summary>
    private string Said(string text) => Tagged(Language.Text(text));

    private void GoTo(string part)
    {
        if (part == "end")
        {
            Over = true;
            return;
        }

        var found = _lines.FindIndex(l => IsPart(l.Written) && l.Written.Trim('=', ' ') == part);
        if (found < 0)
        {
            Wrong(Math.Max(0, _at - 1), $"there is no part '{part}'");
            Over = true;
            return;
        }

        (_at, Part) = (found + 1, part);
    }

    private void Wrong(int line, string what) => GameLog.For<Conversation>().Warn($"{_file}, line {line + 1}: {what}.");
}
