// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;

namespace Borealise.Engine.Editor.Services;

/// <summary>Words of the editor that depend on what they are about.</summary>
public static class Words
{
    /// <summary>"0 problems", "1 problem", "2 problems".</summary>
    public static string Count(int count, string one) => string.Create(CultureInfo.InvariantCulture, $"{count} {one}{(count == 1 ? "" : "s")}");

    /// <summary>A file's name with its middle left out, so that its beginning and its extension can be read.</summary>
    /// <param name="most">The most characters, as one sees them: a letter made of two parts is not cut.</param>
    public static string ShortFile(string name, int most)
    {
        ArgumentNullException.ThrowIfNull(name);
        var letters = new StringInfo(name);
        if (letters.LengthInTextElements <= most || most < 3)
        {
            return name;
        }

        var end = Math.Min(most - 2, new StringInfo(Path.GetExtension(name)).LengthInTextElements + 3);
        return letters.SubstringByTextElements(0, most - 1 - end) + "\u2026" + letters.SubstringByTextElements(letters.LengthInTextElements - end);
    }
}
