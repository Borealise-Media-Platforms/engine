// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

namespace Borealise.Engine.Platform;

/// <summary>The system gave no window: no display to open it on, or no graphics driver to draw it with.</summary>
public sealed class WindowCreationException : Exception
{
    public WindowCreationException()
    {
    }

    public WindowCreationException(string message)
        : base(message)
    {
    }

    public WindowCreationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
