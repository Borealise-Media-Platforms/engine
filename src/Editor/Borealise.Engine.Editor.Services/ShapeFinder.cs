// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>Finds the separate shapes of a picture by what can be seen of it, for cutting a sheet without a grid.</summary>
public static class ShapeFinder
{
    private const byte Seen = 4; // of 255: a trace that an export left behind is no shape

    /// <summary>The rectangles around the shapes, in rows from the top left.</summary>
    /// <param name="least">A shape less wide and less high than this is dust.</param>
    /// <param name="distance">Pieces with no more than so many empty pixels between them are one shape.</param>
    public static IReadOnlyList<Rect> Find(Image image, int least = 4, int distance = 1)
    {
        ArgumentNullException.ThrowIfNull(image);
        distance = Math.Clamp(distance, 0, 256);
        var runs = Runs(image);
        var group = Enumerable.Range(0, runs.Count).ToArray();
        var rowStarts = new int[image.Height + 1];
        for (int y = 0, i = 0; y <= image.Height; y++)
        {
            while (i < runs.Count && runs[i].Y < y)
            {
                i++;
            }

            rowStarts[y] = i;
        }

        int Root(int run)
        {
            while (group[run] != run)
            {
                run = group[run] = group[group[run]];
            }

            return run;
        }

        for (var i = 0; i < runs.Count; i++)
        {
            var (y, from, to) = runs[i];
            for (var above = Math.Max(0, y - distance - 1); above <= y; above++)
            {
                for (var other = rowStarts[above]; other < (above == y ? i : rowStarts[above + 1]) && runs[other].From <= to + distance; other++)
                {
                    if (runs[other].To >= from - distance)
                    {
                        group[Root(i)] = Root(other);
                    }
                }
            }
        }

        var boxes = new Dictionary<int, (int Left, int Top, int Right, int Bottom)>();
        for (var i = 0; i < runs.Count; i++)
        {
            var (y, from, to) = runs[i];
            var root = Root(i);
            boxes[root] = boxes.TryGetValue(root, out var box) ? (Math.Min(box.Left, from), Math.Min(box.Top, y), Math.Max(box.Right, to), Math.Max(box.Bottom, y + 1)) : (from, y, to, y + 1);
        }

        var large = boxes.Values.Where(b => b.Right - b.Left >= least || b.Bottom - b.Top >= least).OrderByDescending(b => (long)(b.Right - b.Left) * (b.Bottom - b.Top)).ToList();
        var kept = new List<(int Left, int Top, int Right, int Bottom)>();
        foreach (var box in large)
        {
            // What lies inside another shape's rectangle belongs to it: the eye of a mask, a spark in a ring.
            if (!kept.Exists(k => k.Left <= box.Left && k.Top <= box.Top && k.Right >= box.Right && k.Bottom >= box.Bottom))
            {
                kept.Add(box);
            }
        }

        return InRows([.. kept.Select(b => new Rect(b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top))]);
    }

    /// <summary>The rectangle around the shape at a pixel; null when nothing is there.</summary>
    public static Rect? At(Image image, Vector2 pixel, int distance = 1) =>
        Find(image, 1, distance).Where(r => r.Contains(pixel)).OrderBy(r => r.Area).Select(r => (Rect?)r).FirstOrDefault();

    /// <summary>In the order one reads them: things about as high up as the first of a row are in it, whatever their heights.</summary>
    public static IReadOnlyList<Rect> InRows(IReadOnlyList<Rect> rectangles)
    {
        ArgumentNullException.ThrowIfNull(rectangles);
        var (left, sorted) = (rectangles.OrderBy(r => r.Y).ToList(), new List<Rect>(rectangles.Count));
        while (left.Count > 0)
        {
            var middle = left[0].Center.Y;
            var row = left.Where(r => r.Y <= middle).ToList();
            sorted.AddRange(row.OrderBy(r => r.X).ThenBy(r => r.Y));
            left.RemoveRange(0, row.Count); // they are the first: sorted by where they begin
        }

        return sorted;
    }

    /// <summary>The stretches of a row that can be seen, row after row.</summary>
    private static List<(int Y, int From, int To)> Runs(Image image)
    {
        var runs = new List<(int, int, int)>();
        for (var y = 0; y < image.Height; y++)
        {
            int? from = null;
            for (var x = 0; x <= image.Width; x++)
            {
                var seen = x < image.Width && image.Pixels[(((y * image.Width) + x) * 4) + 3] >= Seen;
                if (seen)
                {
                    from ??= x;
                }
                else if (from is { } start)
                {
                    runs.Add((y, start, x));
                    from = null;
                }
            }
        }

        return runs;
    }
}
