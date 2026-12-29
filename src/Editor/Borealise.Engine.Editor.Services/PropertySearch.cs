// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Editor.Services;

/// <summary>What the search over Properties leaves of a component: all of it when its name is what was typed, else the rows that are.</summary>
public static class PropertySearch
{
    /// <param name="Everything">All the rows and the tools under them.</param>
    /// <param name="Rows">Of each row, whether it shows.</param>
    /// <param name="Open">The component shows opened, folded before or not.</param>
    public readonly record struct Found(bool Everything, bool[] Rows, bool Open)
    {
        public bool Any => Everything || Array.IndexOf(Rows, true) >= 0;
    }

    /// <param name="folded">The user folded it; a search opens it only for as long as it lasts.</param>
    public static Found In(string? search, string component, IEnumerable<string> labels, bool folded)
    {
        ArgumentNullException.ThrowIfNull(component);
        var text = search?.Trim() ?? "";
        var everything = component.Contains(text, StringComparison.OrdinalIgnoreCase); // nothing typed is in every name
        return new Found(everything, [.. labels.Select(l => everything || l.Contains(text, StringComparison.OrdinalIgnoreCase))], text.Length > 0 || !folded);
    }
}
