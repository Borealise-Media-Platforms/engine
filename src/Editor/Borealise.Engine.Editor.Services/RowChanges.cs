// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Editor.Services;

/// <summary>Makes a list of rows show something else by changing only the rows that differ: the others keep their open menu and the pointer over them.</summary>
public static class RowChanges
{
    /// <param name="of">What a row shows.</param>
    /// <param name="make">A new row that shows it.</param>
    public static void Apply<TRow, TLook>(IList<TRow> rows, IReadOnlyList<TLook> wanted, Func<TRow, TLook?> of, Func<TLook, TRow> make)
        where TLook : notnull
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(wanted);
        ArgumentNullException.ThrowIfNull(of);
        ArgumentNullException.ThrowIfNull(make);
        var coming = new Dictionary<TLook, int>();
        foreach (var look in wanted)
        {
            coming[look] = coming.GetValueOrDefault(look) + 1;
        }

        var at = 0;
        foreach (var look in wanted)
        {
            while (at < rows.Count && !(of(rows[at]) is { } there && coming.GetValueOrDefault(there) > 0))
            {
                rows.RemoveAt(at); // nobody waits for it further down
            }

            if (at >= rows.Count || !EqualityComparer<TLook>.Default.Equals(of(rows[at]), look))
            {
                rows.Insert(at, make(look));
            }

            coming[look]--;
            at++;
        }

        while (rows.Count > at)
        {
            rows.RemoveAt(rows.Count - 1);
        }
    }
}
