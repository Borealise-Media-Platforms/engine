// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-24.

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// What a text field showed before somebody typed in it. Panels show their values again several times a second: that must
/// not make typed text count as applied, or Enter and leaving the field would do nothing with it.
/// </summary>
internal sealed class FieldText
{
    private string _shown = "";

    /// <summary>The value to go back to: Escape, or a text that is refused.</summary>
    public string Shown => _shown;

    /// <summary>The value as it is now. Returns whether the field should show it, which it does not while being typed in.</summary>
    public bool Show(string value, bool typing)
    {
        if (typing)
        {
            return false;
        }

        _shown = value;
        return true;
    }

    /// <summary>Applies <paramref name="text"/> if it is new; it counts as shown from then on. False: refused, put <see cref="Shown"/> back.</summary>
    public bool Take(string text, Func<string, bool?> apply)
    {
        if (text == _shown)
        {
            return true;
        }

        if (apply(text) is null)
        {
            return false;
        }

        _shown = text;
        return true;
    }
}
