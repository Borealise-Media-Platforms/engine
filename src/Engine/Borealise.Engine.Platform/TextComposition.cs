// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

namespace Borealise.Engine.Platform;

/// <summary>
/// The word an on-screen keyboard is still changing. Keyboards that suggest, swipe or add accents send the whole word
/// again at each change; the game's fields only take typed characters and Backspace, so only the difference goes in.
/// </summary>
public sealed class TextComposition(Action<string> type, Action backspace)
{
    private const int Remembered = 256; // more than any keyboard deletes at once
    private string _word = "";
    private string _done = ""; // what was typed before the word: whether its end is an emoji

    /// <summary>The word reads <paramref name="text"/> now.</summary>
    public void Set(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var same = 0;
        while (same < _word.Length && same < text.Length && _word[same] == text[same])
        {
            same++;
        }

        if (same > 0 && char.IsHighSurrogate(text[same - 1]))
        {
            same--; // never half an emoji
        }

        for (var i = same; i < _word.Length; i++)
        {
            if (!char.IsLowSurrogate(_word[i]))
            {
                backspace();
            }
        }

        if (same < text.Length)
        {
            type(text[same..]);
        }

        _word = text;
    }

    /// <summary>The word is done and reads <paramref name="text"/>; with no word open it is plain typed text.</summary>
    public void Commit(string text)
    {
        Set(text);
        Finish();
    }

    /// <summary>The word is done as it stands.</summary>
    public void Finish()
    {
        _done += _word;
        _done = _done.Length > Remembered ? _done[^Remembered..] : _done;
        _word = "";
    }

    /// <summary>The keyboard deletes this many UTF-16 units before the caret. An emoji is two of them and one Backspace.</summary>
    public void Delete(int units)
    {
        Finish();
        while (units > 0)
        {
            units -= DeleteOne();
        }
    }

    /// <summary>The keyboard deletes this many characters before the caret, an emoji being one.</summary>
    public void DeleteCharacters(int count)
    {
        Finish();
        for (var i = 0; i < count; i++)
        {
            DeleteOne();
        }
    }

    private int DeleteOne()
    {
        var units = _done.Length > 1 && char.IsLowSurrogate(_done[^1]) ? 2 : 1;
        _done = _done[..Math.Max(0, _done.Length - units)];
        backspace();
        return units;
    }
}
