// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-22.

namespace Borealise.Engine.Platform;

/// <summary>
/// The word an on-screen keyboard is still changing. Keyboards that suggest, swipe or add accents send the whole word
/// again at each change; the game's fields only take typed characters and Backspace, so only the difference goes in.
/// </summary>
public sealed class TextComposition(Action<string> type, Action backspace)
{
    private string _word = "";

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
    public void Finish() => _word = "";
}
