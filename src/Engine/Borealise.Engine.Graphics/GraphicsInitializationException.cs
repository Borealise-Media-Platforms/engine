// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Graphics;

/// <summary>The graphics backend cannot start on this machine (missing runtime, no suitable GPU, unsupported API version).</summary>
public sealed class GraphicsInitializationException : Exception
{
    public GraphicsInitializationException()
    {
    }

    public GraphicsInitializationException(string message)
        : base(message)
    {
    }

    public GraphicsInitializationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
