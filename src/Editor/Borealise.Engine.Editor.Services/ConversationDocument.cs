// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Text;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>A part of a conversation: its lines, and where its box is in the graph.</summary>
public sealed class ConversationPart
{
    /// <summary>Empty for the top of the file.</summary>
    public string Name { get; internal set; } = "";

    /// <summary>Its lines as they are written, without the one that names it.</summary>
    public string Text { get; internal set; } = "";

    public Vector2 Position { get; set; }

    public IEnumerable<ConversationLine> Lines => Text.Split('\n').Select(ConversationLine.Read);

    /// <summary>The first things that are said, for the box.</summary>
    public string Says => Lines.Where(l => l.Kind == ConversationLineKind.Says).Select(l => $"{l.Who}: {l.Text}").FirstOrDefault() ?? "";

    /// <summary>Where it leads: answers with their text, arrows without one.</summary>
    public IEnumerable<(string To, string Text)> Leads => Lines.Where(l => l.Kind is ConversationLineKind.Answer or ConversationLineKind.GoTo).Select(l => (l.To, l.Text));
}

/// <summary>
/// A conversation (see <see cref="Conversation"/>) open in the Conversations window: its text file taken apart into parts that lead to each
/// other, and put together again as it was written, notes and empty lines too. Boxes that were moved keep their place in the asset's
/// settings, not in the text.
/// </summary>
public sealed class ConversationDocument
{
    private readonly List<string> _undo = [], _redo = [];
    private readonly bool _windowsLines;
    private string _committed, _saved;

    /// <param name="text">The file's text.</param>
    /// <param name="places">Where boxes were put, by part.</param>
    public ConversationDocument(string text, IReadOnlyDictionary<string, Vector2>? places = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        _windowsLines = text.Contains("\r\n", StringComparison.Ordinal);
        Parts = Read(text.Replace("\r\n", "\n", StringComparison.Ordinal));
        _committed = _saved = Write();
        Arrange(places);
    }

    /// <summary>The top of the file first; always there.</summary>
    public List<ConversationPart> Parts { get; private set; }

    public bool IsDirty => Write() != _saved;

    public bool CanUndo => _undo.Count > 0 || Write() != _committed;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>The whole file.</summary>
    public string Text => _windowsLines ? Write().Replace("\n", "\r\n", StringComparison.Ordinal) : Write();

    /// <summary>What is wrong: lines that mean nothing, and parts that are not there or that nothing leads to.</summary>
    public IReadOnlyList<string> Problems
    {
        get
        {
            var problems = new List<string>();
            foreach (var part in Parts)
            {
                var name = part.Name.Length == 0 ? "The top" : part.Name;
                problems.AddRange(part.Lines.Where(l => l.Kind == ConversationLineKind.Wrong).Select(l => $"{name}: {l.Text}."));
                problems.AddRange(part.Leads.Where(l => l.To != "end" && !l.To.Contains("{tag}", StringComparison.Ordinal) && Find(l.To) is null).Select(l => $"{name}: there is no part '{l.To}'."));
            }

            problems.AddRange(Parts.Where(p => p.Name.Length > 0).GroupBy(p => p.Name, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => $"{g.Key}: two parts have this name."));
            return problems;
        }
    }

    public ConversationPart? Find(string name) => Parts.Find(p => p.Name == name);

    /// <summary>A new part with a name that is free.</summary>
    public ConversationPart Add(Vector2 position, string name = "part")
    {
        var free = Free(name);
        var part = new ConversationPart { Name = free, Text = "Somebody: ...\n", Position = position };
        var last = Parts[^1];
        last.Text = last.Text.TrimEnd('\n') + "\n\n"; // an empty line before each part, as people write them
        Parts.Add(part);
        return part;
    }

    /// <summary>An answer that leads there. When nobody asked yet, the last thing said is what is answered.</summary>
    public static void Lead(ConversationPart from, string to, string answer = "...")
    {
        ArgumentNullException.ThrowIfNull(from);
        from.Text = Insert(from.Text, answer.Length == 0 ? $"-> {to}" : $"* {answer} -> {to}");
    }

    /// <summary>Another name, everywhere it is led to.</summary>
    public void Rename(ConversationPart part, string name)
    {
        ArgumentNullException.ThrowIfNull(part);
        name = (name ?? "").Trim().Trim('=').Trim();
        if (part.Name.Length == 0 || name.Length == 0 || name == part.Name)
        {
            return;
        }

        var free = Free(name);
        foreach (var other in Parts)
        {
            other.Text = string.Join('\n', other.Text.Split('\n').Select(l => ConversationLine.Read(l) is { Kind: ConversationLineKind.Answer or ConversationLineKind.GoTo } line && line.To == part.Name
                ? l[..(l.LastIndexOf("->", StringComparison.Ordinal) + 2)] + " " + free : l));
        }

        part.Name = free;
    }

    /// <summary>What leads to it stays and shows as a problem.</summary>
    public void Remove(ConversationPart part)
    {
        if (part is { Name.Length: > 0 })
        {
            Parts.Remove(part);
        }
    }

    /// <summary>Other lines for a part. A line that would begin another part is kept as a note.</summary>
    public static void SetText(ConversationPart part, string text)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(text);
        part.Text = string.Join('\n', text.Replace("\r", "", StringComparison.Ordinal).Split('\n').Select(l => Conversation.IsPart(l.Trim()) ? "// " + l : l)) is var lines && !lines.EndsWith('\n') ? lines + "\n" : lines;
    }

    /// <summary>What changed since the last time becomes one step to undo.</summary>
    public void Commit()
    {
        var now = Write();
        if (now != _committed)
        {
            _undo.Add(_committed);
            _redo.Clear();
            _committed = now;
        }
    }

    public void Undo()
    {
        Commit();
        Step(_undo, _redo);
    }

    public void Redo()
    {
        Commit();
        Step(_redo, _undo);
    }

    public void Saved() => _saved = Write();

    /// <summary>Boxes in columns by how many steps they are from the top.</summary>
    public void Arrange(IReadOnlyDictionary<string, Vector2>? places = null)
    {
        const float Across = 260f, Down = 110f;
        var steps = new Dictionary<string, int>(StringComparer.Ordinal) { [""] = 0 };
        var next = new Queue<ConversationPart>([Parts[0]]);
        while (next.TryDequeue(out var part))
        {
            foreach (var to in part.Leads.Select(l => Find(l.To)).OfType<ConversationPart>().Where(p => !steps.ContainsKey(p.Name)))
            {
                steps[to.Name] = steps[part.Name] + 1;
                next.Enqueue(to);
            }
        }

        var rows = new Dictionary<int, int>();
        foreach (var part in Parts)
        {
            var column = steps.GetValueOrDefault(part.Name, 0); // what nothing leads to stands under the top
            var row = rows[column] = rows.GetValueOrDefault(column, -1) + 1;
            part.Position = places is not null && places.TryGetValue(part.Name, out var place) ? place : new Vector2(column * Across, row * Down);
        }
    }

    private void Step(List<string> from, List<string> to)
    {
        if (from.Count == 0)
        {
            return;
        }

        to.Add(_committed);
        _committed = from[^1];
        from.RemoveAt(from.Count - 1);
        var places = Parts.GroupBy(p => p.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Position, StringComparer.Ordinal);
        Parts = Read(_committed);
        Arrange(places);
    }

    private string Free(string name)
    {
        var free = name;
        for (var i = 2; free == "end" || Find(free) is not null; i++)
        {
            free = $"{name}{i}";
        }

        return free;
    }

    private static string Insert(string text, string line)
    {
        var lines = text.Split('\n').ToList();
        var last = lines.FindLastIndex(l => l.Trim().Length > 0);
        lines.Insert(last + 1, line);
        return string.Join('\n', lines) is var all && all.EndsWith('\n') ? all : all + "\n";
    }

    private static List<ConversationPart> Read(string text)
    {
        var parts = new List<ConversationPart> { new() };
        var lines = new StringBuilder();
        var all = text.Split('\n');
        for (var i = 0; i < all.Length; i++)
        {
            if (Conversation.IsPart(all[i].Trim()))
            {
                parts[^1].Text = lines.ToString();
                lines.Clear();
                parts.Add(new ConversationPart { Name = all[i].Trim().Trim('=').Trim() });
            }
            else
            {
                lines.Append(all[i]).Append(i < all.Length - 1 ? "\n" : "");
            }
        }

        parts[^1].Text = lines.ToString();
        return parts;
    }

    private string Write()
    {
        var text = new StringBuilder();
        foreach (var part in Parts)
        {
            if (part.Name.Length > 0)
            {
                if (text.Length > 0 && text[^1] != '\n')
                {
                    text.Append('\n');
                }

                text.Append("== ").Append(part.Name).Append('\n');
            }

            text.Append(part.Text);
        }

        return text.ToString();
    }
}
