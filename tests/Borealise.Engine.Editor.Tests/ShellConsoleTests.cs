// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Microsoft.Extensions.Logging;
using Borealise.Engine.Core.Logging;
using Borealise.Engine.Editor.Shell.Logs;

namespace Borealise.Engine.Editor.Tests;

public sealed class ShellConsoleTests
{
    private static LogEntry Entry(LogLevel level, string message, string category = "Game.Player") =>
        new(DateTimeOffset.UnixEpoch, level, category, default, message, null, []);

    [Fact]
    public void LevelSwitchesPutTraceAndDebugUnderInfo()
    {
        var levels = (Info: false, Warnings: true, Errors: false);
        Assert.False(ConsoleView.Shows(Entry(LogLevel.Debug, "d"), levels));
        Assert.True(ConsoleView.Shows(Entry(LogLevel.Warning, "w"), levels));
        Assert.False(ConsoleView.Shows(Entry(LogLevel.Critical, "c"), levels));
        Assert.True(ConsoleView.Shows(Entry(LogLevel.Trace, "t"), (true, false, false)));
    }

    [Fact]
    public void TheFilterMatchesMessageAndLoggerIgnoringCase()
    {
        var entry = Entry(LogLevel.Information, "Coin collected");
        Assert.True(ConsoleView.Matches(entry, ""));
        Assert.True(ConsoleView.Matches(entry, "COIN"));
        Assert.True(ConsoleView.Matches(entry, "player"));
        Assert.False(ConsoleView.Matches(entry, "enemy"));
    }

    [Fact]
    public void RuleCandidatesAreLoggersAndTheirNamespacesWithoutExistingRules()
    {
        var rules = new Dictionary<string, LogLevel> { ["Game"] = LogLevel.Debug };
        Assert.Equal(["Game.Enemy", "Game.Player", "Scripts"], ConsoleLevels.Candidates(["Game.Player", "Game.Enemy", "Scripts"], rules));
    }
}
