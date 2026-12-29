// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using System.Text;
using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI;

/// <summary>How one letter of a <see cref="RichText"/> looks.</summary>
/// <param name="Color">Null: the text's.</param>
/// <param name="Accent">The accent of the theme instead of a color.</param>
/// <param name="Scale">Times the size of the text.</param>
public readonly record struct TextLook(Color? Color, bool Accent, float Scale, bool Bold, bool Italic, bool Wave, bool Shake);

/// <summary>
/// A text with marks in it, as a <see cref="Widgets.Label"/> with <see cref="Widgets.Label.Markup"/> shows it:
/// <code>[b]Take[/b] the [color=#ffcc00]golden[/color] key [icon=key], press [action=Jump]</code>
/// <list type="bullet">
/// <item><c>[b]</c>, <c>[i]</c>, <c>[color=#ffcc00]</c>, <c>[color=accent]</c>, <c>[size=1.5]</c>, <c>[wave]</c> and <c>[shake]</c> last until
/// the same with a stroke: <c>[/b]</c>. <c>[icon=key]</c> is the picture of the project called key, <c>[action=Jump]</c> what the player presses for it.</item>
/// <item>What is no mark, or is not closed, is shown as it is written. <c>[[</c> is a bracket.</item>
/// </list>
/// Text that players write goes through <see cref="Escape"/>, so that nobody paints with their name.
/// </summary>
public sealed class RichText
{
    /// <summary>A picture in a line is at most so many times as wide as it is high.</summary>
    internal const float WidestIcon = 4f;

    private const char IconPlace = '\uFFFC';
    private const float Smallest = 0.25f, Largest = 4f;
    private static readonly TextLook PlainLook = new(null, false, 1f, false, false, false, false);
    private readonly List<(int Start, int End, TextLook Look)> _looks;

    private RichText(string plain, List<(int Start, int End, TextLook Look)> looks, List<(int Index, string Name, float Scale)> icons, List<string> actions)
    {
        (Plain, _looks, Icons, Actions) = (plain, looks, icons, actions);
        Moves = looks.Exists(l => l.Look.Wave || l.Look.Shake);
    }

    /// <summary>What is read, without the marks; a picture is one character.</summary>
    public string Plain { get; }

    /// <summary>The pictures: at which character, by which name, how large.</summary>
    public IReadOnlyList<(int Index, string Name, float Scale)> Icons { get; }

    /// <summary>The input actions it names.</summary>
    public IReadOnlyList<string> Actions { get; }

    /// <summary>Something in it waves or shakes.</summary>
    public bool Moves { get; }

    /// <summary>The text without marks, for copying and for a screen reader.</summary>
    public string Copied => Plain.Replace(IconPlace.ToString(), "", StringComparison.Ordinal);

    /// <summary>Makes a text show as it is written, whatever is in it.</summary>
    public static string Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Replace("[", "[[", StringComparison.Ordinal);
    }

    /// <param name="hint">What to press for an action; null keeps the action's name.</param>
    public static RichText Parse(string text, Func<string, string>? hint = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var (plain, looks, icons, actions) = (new StringBuilder(text.Length), new List<(int, int, TextLook)>(), new List<(int, string, float)>(), new List<string>());
        var open = new List<(string Name, TextLook Look, string Value)>();
        var look = PlainLook;
        var from = 0;
        void Turn()
        {
            if (plain.Length > from && look != PlainLook)
            {
                looks.Add((from, plain.Length, look));
            }

            from = plain.Length;
        }

        for (var i = 0; i < text.Length;)
        {
            if (text[i] != '[')
            {
                plain.Append(text[i++]);
                continue;
            }

            if (i + 1 < text.Length && text[i + 1] == '[')
            {
                plain.Append('[');
                i += 2;
                continue;
            }

            if (Mark(text, i) is not var (name, value, closes, end))
            {
                plain.Append(text[i++]);
                continue;
            }

            if (closes)
            {
                var last = open.FindLastIndex(o => o.Name == name);
                if (last < 0)
                {
                    plain.Append(text, i, end - i);
                }
                else
                {
                    Turn();
                    open.RemoveAt(last);
                    look = open.Aggregate(PlainLook, (l, o) => With(l, o.Name, o.Value)!.Value);
                }

                i = end;
                continue;
            }

            switch (name)
            {
                case "icon":
                    icons.Add((plain.Length, value, look.Scale));
                    plain.Append(IconPlace);
                    break;
                case "action":
                    actions.Add(value);
                    plain.Append(hint?.Invoke(value) is { Length: > 0 } said ? said : value);
                    break;
                default:
                    if (With(look, name, value) is not { } next || !IsClosed(text, end, name))
                    {
                        plain.Append(text, i, end - i);
                        break;
                    }

                    Turn();
                    open.Add((name, look, value));
                    look = next;
                    break;
            }

            i = end;
        }

        Turn();
        return new RichText(plain.ToString(), looks, icons, actions);
    }

    /// <summary>The marks of a text without the ones that say nothing about its content, in order of name: a translation has to have the same.</summary>
    public static IReadOnlyList<string> Marks(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var marks = new List<string>();
        for (var i = 0; i < text.Length;)
        {
            if (text[i] != '[')
            {
                i++;
            }
            else if (i + 1 < text.Length && text[i + 1] == '[')
            {
                i += 2;
            }
            else if (Mark(text, i) is var (_, _, _, end))
            {
                marks.Add(text[i..end]);
                i = end;
            }
            else
            {
                i++;
            }
        }

        marks.Sort(StringComparer.Ordinal);
        return marks;
    }

    /// <summary>How a character of <see cref="Plain"/> looks.</summary>
    public TextLook LookAt(int index)
    {
        foreach (var (start, end, look) in _looks)
        {
            if (index < end)
            {
                return index >= start ? look : PlainLook;
            }
        }

        return PlainLook;
    }

    /// <summary>The same as another text, which is a beginning of this one with something else after it (an ellipsis).</summary>
    internal RichText Cut(string text, int kept) =>
        new(text, [.. _looks.Where(l => l.Start < kept).Select(l => (l.Start, Math.Min(l.End, kept), l.Look))], [.. Icons.Where(i => i.Index < kept)], [.. Actions]);

    /// <summary>What the layout has to know, for a text of a size in pixels.</summary>
    internal List<TextRun> Runs(float size, Func<string, float?> aspect)
    {
        var runs = new List<TextRun>(_looks.Count + Icons.Count);
        var icon = 0;
        void Add(int start, int end, in TextLook look)
        {
            for (; icon < Icons.Count && Icons[icon].Index < end; icon++)
            {
                var at = Icons[icon].Index;
                Letters(start, at, look);
                var high = size * look.Scale;
                runs.Add(new TextRun(at, at + 1, look.Scale, 0f, aspect(Icons[icon].Name) is { } wide ? high * Math.Clamp(wide, 0.1f, WidestIcon) : 0.01f));
                start = at + 1;
            }

            Letters(start, end, look);
        }

        void Letters(int start, int end, in TextLook look)
        {
            if (end > start && (look.Scale != 1f || look.Bold))
            {
                runs.Add(new TextRun(start, end, look.Scale, look.Bold ? UIPainter.Thicker(size * look.Scale) : 0f));
            }
        }

        var done = 0;
        foreach (var (start, end, look) in _looks)
        {
            Add(done, start, PlainLook);
            Add(start, end, look);
            done = end;
        }

        Add(done, Plain.Length, PlainLook);
        return runs;
    }

    private static bool IsClosed(string text, int from, string name) => text.IndexOf($"[/{name}]", from, StringComparison.OrdinalIgnoreCase) >= 0;

    private static TextLook? With(TextLook look, string name, string value) => name switch
    {
        "b" => look with { Bold = true },
        "i" => look with { Italic = true },
        "wave" => look with { Wave = true },
        "shake" => look with { Shake = true },
        "size" => look with { Scale = float.Parse(value, CultureInfo.InvariantCulture) },
        "color" => value.Equals("accent", StringComparison.OrdinalIgnoreCase) ? look with { Color = null, Accent = true } : look with { Color = ReadColor(value), Accent = false },
        _ => null,
    };

    /// <summary>The mark that begins at a bracket, and where it ends; null when it is none.</summary>
    private static (string Name, string Value, bool Closes, int End)? Mark(string text, int at)
    {
        var end = text.IndexOf(']', at);
        if (end < 0 || end - at > 80)
        {
            return null;
        }

        var inside = text[(at + 1)..end];
        var closes = inside.StartsWith('/');
        var name = closes ? inside[1..] : inside;
        var value = "";
        if (name.IndexOf('=', StringComparison.Ordinal) is > 0 and var equals && !closes)
        {
            (name, value) = (name[..equals], name[(equals + 1)..].Trim());
        }

        name = name.ToLowerInvariant();
        var known = (name, closes) switch
        {
            ("b" or "i" or "wave" or "shake", _) => value.Length == 0,
            ("size" or "color", true) => true,
            ("size", _) => float.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var scale) && scale is >= Smallest and <= Largest,
            ("color", _) => value.Equals("accent", StringComparison.OrdinalIgnoreCase) || ReadColor(value) is not null,
            ("icon" or "action", false) => value.Length > 0,
            _ => false,
        };
        return known ? (name, value, closes, end + 1) : null;
    }

    private static Color? ReadColor(string text)
    {
        if (text.Length is not (7 or 9) || text[0] != '#' || !uint.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        var rgba = text.Length == 7 ? (value << 8) | 0xFF : value;
        return new Color(((rgba >> 24) & 0xFF) / 255f, ((rgba >> 16) & 0xFF) / 255f, ((rgba >> 8) & 0xFF) / 255f, (rgba & 0xFF) / 255f);
    }
}
