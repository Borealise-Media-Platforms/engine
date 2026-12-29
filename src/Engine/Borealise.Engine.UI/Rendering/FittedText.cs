// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI;

/// <summary>What a text does when there is more of it than room.</summary>
/// <param name="MaxLines">How many lines it may have; 0: any number.</param>
/// <param name="ShrinkTo">The smallest font size it may get, in logical pixels; 0: it keeps its own.</param>
/// <param name="FillsWidth">Aligned within the whole width instead of being as wide as it is.</param>
internal readonly record struct TextWishes(bool Wrap, int MaxLines, float ShrinkTo, bool Ellipsis, bool KeepsShortWords, TextAlign Align, bool FillsWidth, float LineSpacing, float LetterSpacing);

/// <summary>
/// The layouts of a text that shrinks, wraps up to some lines or ends in an ellipsis, for every widget that shows a text. The last few are kept:
/// one layout pass measures a text at two or three widths, and nothing is laid out again while it stays the same.
/// </summary>
internal sealed class FittedText
{
    private const int Kept = 4, Tries = 6;
    private readonly (Key Key, Result Result)[] _known = new (Key, Result)[Kept];
    private int _next;

    internal readonly record struct Key(string Text, RichText? Rich, Font Font, float Size, float Width, TextWishes Wishes, float Most, float Scale);

    /// <param name="Rich">The marks of what is shown, when the text has any.</param>
    /// <param name="FontSize">In logical pixels.</param>
    /// <param name="Size">In logical pixels: as wide as its widest line.</param>
    /// <param name="Cut">Some of it is not shown.</param>
    internal sealed record Result(TextLayout Layout, RichText? Rich, float FontSize, Vector2 Size, bool Cut);

    /// <param name="width">In logical pixels; infinite: as wide as it is.</param>
    /// <param name="most">It is not larger than this, whatever its style says (<see cref="UIElement.EvenText"/>).</param>
    /// <param name="aspect">How wide a picture of a name is for its height; null: there is none.</param>
    public Result Get(UIElement owner, string text, RichText? rich, in ResolvedStyle style, float width, in TextWishes wishes, float most = float.PositiveInfinity, Func<string, float?>? aspect = null)
    {
        var font = style.Font ?? owner.Context?.DefaultFont ?? throw new InvalidOperationException("Text needs a font: the element is not in a UI context and has none set.");
        var scale = owner.Context is { } context ? context.Scale * context.FramebufferScale : 1f;
        var key = new Key(text, rich, font, style.FontSize, width, wishes, most, scale);
        foreach (var known in _known)
        {
            if (known.Result is not null && known.Key == key)
            {
                return known.Result;
            }
        }

        var result = Make(key, aspect ?? (static _ => null));
        _known[_next] = (key, result);
        _next = (_next + 1) % Kept;
        return result;
    }

    private static Result Make(in Key key, Func<string, float?> aspect)
    {
        var (wishes, rich, font, scale, room) = (key.Wishes, key.Rich, key.Font, key.Scale, key.Width * key.Scale);
        var text = rich?.Plain ?? key.Text;
        text = wishes.KeepsShortWords ? Joined(text) : text;
        TextLayout Set(string shown, RichText? marks, float size, bool aligned) => TextLayout.Create(
            shown, new TextStyle(font, size * scale, aligned ? wishes.Align : TextAlign.Left, wishes.Wrap, wishes.LineSpacing, wishes.LetterSpacing * scale), wishes.Wrap || aligned ? room : float.PositiveInfinity,
            marks is null ? [] : marks.Runs(size * scale, aspect));

        bool Holds(TextLayout layout) => wishes.Wrap ? wishes.MaxLines <= 0 || layout.Lines.Count <= wishes.MaxLines : Widest(layout) <= room + 0.5f;
        var size = MathF.Min(key.Size, key.Most);
        var layout = Set(text, rich, size, aligned: false);
        if (float.IsFinite(room) && wishes.ShrinkTo > 0f && wishes.ShrinkTo < size && !(Holds(layout) && WordsWhole(layout)))
        {
            var (low, high) = (wishes.ShrinkTo, size);
            (size, layout) = (low, Set(text, rich, low, aligned: false));
            for (var i = 0; i < Tries && Holds(layout) && high - low > 0.25f; i++)
            {
                var middle = (low + high) / 2f;
                if (Set(text, rich, middle, aligned: false) is var tried && Holds(tried) && WordsWhole(tried))
                {
                    (low, size, layout) = (middle, middle, tried);
                }
                else
                {
                    high = middle;
                }
            }
        }

        var cut = float.IsFinite(room) && !Holds(layout);
        if (cut && (wishes.Wrap || (wishes.Ellipsis && layout.Lines.Count == 1)))
        {
            // As much of it as fits with the dots after it.
            var dots = !wishes.Ellipsis ? "" : font.HasGlyph('…') ? "…" : "...";
            var (least, most) = (0, text.Length);
            var (shown, marks) = (dots, rich?.Cut(dots, 0));
            layout = Set(shown, marks, size, aligned: false);
            while (least < most)
            {
                var end = (least + most + 1) / 2;
                var kept = text.AsSpan(0, char.IsHighSurrogate(text[end - 1]) ? end - 1 : end).TrimEnd();
                var tried = string.Concat(kept, dots);
                var triedMarks = rich?.Cut(tried, kept.Length);
                if (Set(tried, triedMarks, size, aligned: false) is var fits && Holds(fits))
                {
                    (least, shown, marks, layout) = (end, tried, triedMarks, fits);
                }
                else
                {
                    most = end - 1;
                }
            }

            (text, rich) = (shown, marks);
        }

        var widest = new Vector2(Widest(layout), layout.Size.Y) / scale;
        if (wishes.Align != TextAlign.Left && float.IsFinite(room) && (wishes.Wrap || wishes.FillsWidth))
        {
            layout = Set(text, rich, size, aligned: true);
        }

        return new Result(layout, rich, size, widest, cut);
    }

    private static float Widest(TextLayout layout)
    {
        var widest = 0f;
        for (var i = 0; i < layout.Lines.Count; i++)
        {
            widest = MathF.Max(widest, layout.Lines[i].Width);
        }

        return widest;
    }

    /// <summary>Whether no word is broken in two for want of room.</summary>
    private static bool WordsWhole(TextLayout layout)
    {
        for (var i = 1; i < layout.Lines.Count; i++)
        {
            var start = layout.Lines[i].Start;
            if (start > 0 && start == layout.Lines[i - 1].End && !char.IsWhiteSpace(layout.Text[start - 1]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Ties words of one letter to the next one, so that no line ends in "w", "z" or "a". As long as the text itself.</summary>
    internal static string Joined(string text)
    {
        char[]? joined = null;
        for (var i = 1; i < text.Length - 1; i++)
        {
            if (text[i] == ' ' && char.IsLetter(text[i - 1]) && (i == 1 || !char.IsLetterOrDigit(text[i - 2])) && text[i + 1] != ' ')
            {
                (joined ??= text.ToCharArray())[i] = '\u00A0';
            }
        }

        return joined is null ? text : new string(joined);
    }
}
