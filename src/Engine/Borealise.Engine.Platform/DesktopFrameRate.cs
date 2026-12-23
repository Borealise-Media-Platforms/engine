// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

namespace Borealise.Engine.Platform;

/// <summary>How many frames a second a desktop window runs, by its limits and by who sees it.</summary>
internal static class DesktopFrameRate
{
    /// <summary>
    /// Updates a second while minimized; nothing is drawn. Enough for the fixed steps (at most 8 a frame) and for voice,
    /// whose players queue about 60 ms ahead.
    /// </summary>
    public const int Minimized = 30;

    private const int UnknownDisplay = 60;

    /// <param name="limit">The window's limit: frames a second, or a <see cref="FrameRate"/> value.</param>
    /// <param name="unfocusedLimit">The limit without the focus, on top of <paramref name="limit"/>; 0 for none.</param>
    /// <param name="displayRate">The monitor's refresh rate as the system reports it; 0 when it does not.</param>
    /// <returns>Frames a second; 0 for no limit.</returns>
    public static int Of(bool minimized, bool focused, int limit, int unfocusedLimit, int displayRate)
    {
        if (minimized)
        {
            return Minimized;
        }

        var rate = limit == FrameRate.Display ? OfDisplay(displayRate) : limit;
        return focused || unfocusedLimit == 0 ? rate
            : rate == FrameRate.Unlimited ? unfocusedLimit
            : Math.Min(rate, unfocusedLimit);
    }

    /// <summary>Windows rounds 59.94 Hz down to 59 (119, 143, 239 alike): one frame a second would then show twice.</summary>
    private static int OfDisplay(int reported) => reported switch
    {
        <= 0 => UnknownDisplay,
        59 or 119 or 143 or 239 => reported + 1,
        _ => reported,
    };
}
