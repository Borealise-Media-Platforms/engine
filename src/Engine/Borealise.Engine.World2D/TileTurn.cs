// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>
/// How a painted tile is turned over, as map editors store it: swapped along its diagonal first, then flipped. The eight mixes are
/// all quarter turns and mirror images.
/// </summary>
[Flags]
public enum TileTurn
{
    None = 0,

    /// <summary>Left to right.</summary>
    FlipX = 1,

    /// <summary>Upside down.</summary>
    FlipY = 2,

    /// <summary>The top right corner and the bottom left one change places.</summary>
    Swap = 4,

    /// <summary>A quarter turn to the right.</summary>
    Clockwise = Swap | FlipX,

    Half = FlipX | FlipY,

    /// <summary>A quarter turn to the left.</summary>
    CounterClockwise = Swap | FlipY,
}

public static class TileTurns
{
    /// <summary>Both turns, one after the other.</summary>
    public static TileTurn Then(this TileTurn first, TileTurn next)
    {
        var flips = first & TileTurn.Half;
        if ((next & TileTurn.Swap) != 0 && flips is TileTurn.FlipX or TileTurn.FlipY)
        {
            flips ^= TileTurn.Half; // behind a swap, across is up and down
        }

        return flips ^ (first & TileTurn.Swap) ^ next;
    }

    /// <summary>The same as flips of the picture, and then a quarter turn to the left or none: how it is drawn.</summary>
    public static (bool FlipX, bool FlipY, bool Quarter) Look(this TileTurn turn)
    {
        var (x, y) = ((turn & TileTurn.FlipX) != 0, (turn & TileTurn.FlipY) != 0);
        return (turn & TileTurn.Swap) != 0 ? (!y, x, true) : (x, y, false);
    }

    /// <summary>Where a point of the tile goes, in cells: (0, 0) is its bottom-left corner, (1, 1) the top-right one.</summary>
    public static Vector2 Apply(this TileTurn turn, Vector2 point)
    {
        var (x, y) = (turn & TileTurn.Swap) != 0 ? (1f - point.Y, 1f - point.X) : (point.X, point.Y);
        return new Vector2((turn & TileTurn.FlipX) != 0 ? 1f - x : x, (turn & TileTurn.FlipY) != 0 ? 1f - y : y);
    }
}
