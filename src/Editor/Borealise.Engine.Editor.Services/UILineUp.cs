// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;

namespace Borealise.Engine.Editor.Services;

/// <summary>How things that lie somewhere would be lined up by a row, a column or a grid.</summary>
/// <param name="Order">The rectangles' indices, from the first to the last.</param>
/// <param name="Overlap">They lay over each other: lined up, they move apart.</param>
public sealed record UILineUp(LayoutMode Mode, int Columns, float Gap, Align Align, IReadOnlyList<int> Order, bool Overlap)
{
    private const float Same = 2f;

    /// <summary>Reads from where things are how they were meant.</summary>
    /// <param name="wanted">What they become; null to guess: a grid with two rows and two columns or more, else a row or a column.</param>
    public static UILineUp Of(IReadOnlyList<Rect> places, LayoutMode? wanted = null)
    {
        ArgumentNullException.ThrowIfNull(places);
        var rows = Lines(places, r => r.Y, r => r.Height);
        var columns = Lines(places, r => r.X, r => r.Width);
        var mode = wanted ?? (rows.Count > 1 && columns.Count > 1 && rows.Count * columns.Count < places.Count + columns.Count ? LayoutMode.Grid
            : columns.Count > rows.Count ? LayoutMode.Row : LayoutMode.Column);
        List<int> order = mode switch
        {
            LayoutMode.Row => [.. Enumerable.Range(0, places.Count).OrderBy(i => places[i].Center.X)],
            LayoutMode.Column => [.. Enumerable.Range(0, places.Count).OrderBy(i => places[i].Center.Y)],
            LayoutMode.Grid => [.. rows.SelectMany(r => r.OrderBy(i => places[i].Center.X))],
            _ => [.. Enumerable.Range(0, places.Count)],
        };
        if (mode == LayoutMode.Absolute)
        {
            return new UILineUp(mode, 1, 0f, Align.Start, order, false);
        }

        List<float> gaps = [];
        void Between(IReadOnlyList<int> line, bool level)
        {
            for (var i = 1; i < line.Count; i++)
            {
                var (a, b) = (places[line[i - 1]], places[line[i]]);
                gaps.Add(level ? b.X - a.X - a.Width : b.Y - a.Y - a.Height);
            }
        }

        if (mode == LayoutMode.Grid)
        {
            rows.ForEach(r => Between([.. r.OrderBy(i => places[i].Center.X)], level: true));
            columns.ForEach(c => Between([.. c.OrderBy(i => places[i].Center.Y)], level: false));
        }
        else
        {
            Between(order, mode == LayoutMode.Row);
        }

        gaps.Sort();
        var gap = gaps.Count == 0 ? 0f : gaps[gaps.Count / 2];
        return new UILineUp(mode, mode == LayoutMode.Grid ? Math.Max(1, rows.Max(r => r.Count)) : 1, MathF.Max(0f, MathF.Round(gap)), AlignOf(places, mode), order, gaps.Exists(g => g < -Same));
    }

    /// <summary>What lies beside each other, by its middle being within the others: the rows, or with x and width the columns.</summary>
    private static List<List<int>> Lines(IReadOnlyList<Rect> places, Func<Rect, float> start, Func<Rect, float> length)
    {
        List<List<int>> lines = [];
        float from = 0f, to = 0f;
        foreach (var i in Enumerable.Range(0, places.Count).OrderBy(i => start(places[i]) + (length(places[i]) / 2f)))
        {
            var (at, end) = (start(places[i]), start(places[i]) + length(places[i]));
            var middle = (at + end) / 2f;
            if (lines.Count > 0 && middle < to && (from + to) / 2f > at)
            {
                lines[^1].Add(i);
                (from, to) = (MathF.Min(from, at), MathF.Max(to, end));
            }
            else
            {
                lines.Add([i]);
                (from, to) = (at, end);
            }
        }

        return lines;
    }

    /// <summary>Across the row or column: where they agree best, at their beginnings, middles or ends.</summary>
    private static Align AlignOf(IReadOnlyList<Rect> places, LayoutMode mode)
    {
        float Spread(float at) => places.Count == 0 ? 0f : mode == LayoutMode.Row
            ? places.Max(r => r.Y + (r.Height * at)) - places.Min(r => r.Y + (r.Height * at))
            : places.Max(r => r.X + (r.Width * at)) - places.Min(r => r.X + (r.Width * at));
        var (first, middle, last) = (Spread(0f), Spread(0.5f), Spread(1f));
        return first <= middle + 0.5f && first <= last + 0.5f ? Align.Start : middle <= last + 0.5f ? Align.Center : Align.End;
    }
}
