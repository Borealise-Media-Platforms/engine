// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-01.

namespace MNVTEngine.Discord;

/// <summary>Discord refused or failed a request (sign-in declined, an expired token); the message is Discord's.</summary>
public sealed class DiscordException : Exception
{
    public DiscordException()
    {
    }

    public DiscordException(string message)
        : base(message)
    {
    }

    public DiscordException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
