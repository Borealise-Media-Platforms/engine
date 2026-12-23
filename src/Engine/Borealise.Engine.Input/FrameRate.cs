// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

namespace Borealise.Engine;

/// <summary>Values of a window's frame rate limit that are not a number of frames a second.</summary>
public static class FrameRate
{
    /// <summary>As many frames as the computer draws.</summary>
    public const int Unlimited = 0;

    /// <summary>As many as the monitor the window is on shows.</summary>
    public const int Display = -1;
}
