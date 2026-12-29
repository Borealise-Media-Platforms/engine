// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Editor.Services;

/// <summary>A thing on a toolbar.</summary>
/// <param name="Full">The width it would like; 0 when it is not shown at all.</param>
/// <param name="Least">The width it can do with: a text field gets narrower before anything is hidden.</param>
/// <param name="Rank">The lowest goes first when there is no room.</param>
public readonly record struct ToolWidth(double Full, double Least, int Rank);

/// <summary>Which things of a toolbar fit on its one row, and which go to the menu at its end.</summary>
public static class ToolFit
{
    /// <summary>The rank of what is never hidden: saving, undo, Play.</summary>
    public const int Always = int.MaxValue;

    /// <summary>The width each thing gets; null: it goes to the menu.</summary>
    /// <param name="more">The width of the button that opens the menu.</param>
    public static double?[] Of(IReadOnlyList<ToolWidth> tools, double room, double more)
    {
        ArgumentNullException.ThrowIfNull(tools);
        var shown = new bool[tools.Count];
        Array.Fill(shown, true);
        var left = room;
        while (Sum(t => t.Least) > left)
        {
            var next = -1;
            for (var i = 0; i < tools.Count; i++)
            {
                if (shown[i] && tools[i] is { Full: > 0, Rank: < Always } && (next < 0 || tools[i].Rank <= tools[next].Rank)) // of equals the last
                {
                    next = i;
                }
            }

            if (next < 0)
            {
                break;
            }

            shown[next] = false;
            left = room - more;
        }

        var (full, least) = (Sum(t => t.Full), Sum(t => t.Least));
        var part = full <= left ? 0 : full > least ? Math.Min(1, (full - left) / (full - least)) : 0;
        return [.. tools.Select((t, i) => shown[i] ? t.Full - ((t.Full - t.Least) * part) : (double?)null)];

        double Sum(Func<ToolWidth, double> width) => tools.Where((_, i) => shown[i]).Sum(width);
    }
}
