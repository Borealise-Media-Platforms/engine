// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// Where the files of the Project panel are drawn: tiles in rows, or below <see cref="SmallestTile"/> a plain list with one file in a
/// row. The panel draws only the ones it shows, so a folder of thousands costs no more than a small one.
/// </summary>
public readonly record struct TileLayout(int Count, double Width, double Size)
{
    public const double SmallestTile = 40;
    public const double Least = 16;
    public const double Most = 144;

    private const double RowHeight = 22;
    private const double Edge = 4;
    private const double NameHeight = 32; // two lines

    public bool IsList => Size < SmallestTile;

    public int Columns => IsList ? 1 : Math.Max(1, (int)((Width - (2 * Edge)) / (Size + 16)));

    public double CellWidth => IsList ? Math.Max(1, Width) : Math.Max(1, (Width - (2 * Edge)) / Columns);

    public double CellHeight => IsList ? RowHeight : Size + 12 + NameHeight;

    public int Rows => (Count + Columns - 1) / Columns;

    public double Height => (Rows * CellHeight) + (IsList ? 0 : 2 * Edge);

    /// <summary>A file's place, its left top corner.</summary>
    public (double X, double Y) At(int index) => (EdgeNow + (index % Columns * CellWidth), EdgeNow + (index / Columns * CellHeight));

    /// <summary>The file at a point, or -1.</summary>
    public int Hit(double x, double y)
    {
        var (column, row) = ((int)Math.Floor((x - EdgeNow) / CellWidth), (int)Math.Floor((y - EdgeNow) / CellHeight));
        var index = (row * Columns) + column;
        return column >= 0 && column < Columns && row >= 0 && index < Count ? index : -1;
    }

    /// <summary>The files to draw for a window over the panel: the first and the one after the last.</summary>
    public (int From, int To) Shown(double top, double height)
    {
        var first = Math.Max(0, (int)Math.Floor((top - EdgeNow) / CellHeight));
        var last = Math.Max(first, (int)Math.Ceiling((top + height - EdgeNow) / CellHeight));
        return (Math.Min(Count, first * Columns), Math.Min(Count, last * Columns));
    }

    /// <summary>The file an arrow key goes to; from none to the first.</summary>
    public int Step(int from, int across, int down)
    {
        if (Count == 0)
        {
            return -1;
        }

        if (from < 0)
        {
            return 0;
        }

        var to = from + across + (down * Columns);
        return down != 0 && (to < 0 || (to >= Count && from / Columns == (Count - 1) / Columns)) ? from : Math.Clamp(to, 0, Count - 1);
    }

    private double EdgeNow => IsList ? 0 : Edge;
}

/// <summary>What is picked in a list of files, by their keys: one, or several with Ctrl and Shift, as every file manager does it.</summary>
public sealed class PickedFiles
{
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);
    private string? _anchor;

    public int Count => _keys.Count;

    /// <summary>The one picked last, which the arrow keys go on from.</summary>
    public string? Current { get; private set; }

    public bool Has(string key) => _keys.Contains(key);

    public void Clear()
    {
        _keys.Clear();
        (Current, _anchor) = (null, null);
    }

    public void Only(params IEnumerable<string> keys)
    {
        Clear();
        _keys.UnionWith(keys);
        Current = _anchor = _keys.LastOrDefault();
    }

    /// <summary>A click or an arrow key on <paramref name="key"/>.</summary>
    /// <param name="order">All keys, as they are shown.</param>
    /// <param name="toggle">Ctrl: adds it or takes it out.</param>
    /// <param name="range">Shift: everything from the one picked before.</param>
    public void Pick(IReadOnlyList<string> order, string key, bool toggle, bool range)
    {
        ArgumentNullException.ThrowIfNull(order);
        var (from, to) = (_anchor is null ? -1 : Index(order, _anchor), Index(order, key));
        if (range && from >= 0 && to >= 0)
        {
            if (!toggle)
            {
                _keys.Clear();
            }

            for (var i = Math.Min(from, to); i <= Math.Max(from, to); i++)
            {
                _keys.Add(order[i]);
            }

            Current = key; // the start of the range stays for the next one
        }
        else if (toggle)
        {
            if (!_keys.Remove(key))
            {
                _keys.Add(key);
            }

            Current = _anchor = key;
        }
        else
        {
            Only(key);
        }
    }

    /// <summary>Forgets what is not there any more.</summary>
    public void Keep(IReadOnlyCollection<string> there)
    {
        _keys.IntersectWith(there);
        Current = Current is { } current && there.Contains(current) ? current : null;
        _anchor = _anchor is { } anchor && there.Contains(anchor) ? anchor : null;
    }

    private static int Index(IReadOnlyList<string> order, string key)
    {
        for (var i = 0; i < order.Count; i++)
        {
            if (order[i] == key)
            {
                return i;
            }
        }

        return -1;
    }
}
