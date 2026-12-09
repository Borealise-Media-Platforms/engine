// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Microsoft.Extensions.Logging.Abstractions;
using Borealise.Engine.Discord;

namespace Borealise.Engine.Discord.Tests;

public sealed class DiscordClientTests
{
    [Fact]
    public void TheClient_RunsWithoutASignIn_AndHasNoFriendsThen()
    {
        // Real SDK: with or without a Discord app on this machine, an unknown application changes nothing for the game.
        using var client = new DiscordClient(1, NullLogger.Instance, launchCommand: null, TimeSpan.Zero);
        client.Set(new DiscordActivity(Details: "Testing"));
        client.Update();
        client.Set(null);
        client.Update();

        Assert.False(client.SignedIn);
        Assert.Empty(client.Friends());
    }

    [Fact]
    public void Callbacks_SurviveGarbageCollections()
    {
        // The SDK calls back (and frees its callback data) after the call that registered it returned; the delegates
        // must outlive collections in between, or the process fails fast.
        using var client = new DiscordClient(1, NullLogger.Instance, launchCommand: null, TimeSpan.Zero);
        for (var i = 0; i < 30; i++)
        {
            client.Set(new DiscordActivity(Details: $"Testing {i}"));
            client.Update();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Thread.Sleep(20);
            client.Update();
        }

        Assert.False(client.SignedIn);
    }
}
