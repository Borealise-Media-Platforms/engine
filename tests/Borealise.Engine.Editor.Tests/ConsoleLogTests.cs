// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Core.Logging;
using Borealise.Engine.Editor.Services;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Editor.Tests;

public sealed class ConsoleLogTests : IDisposable
{
    private static readonly ConsoleFilter All = ConsoleFilter.Everything, Collapsed = All with { Collapse = true };
    private readonly InMemoryLoggerProvider _logs = new(capacity: 5000);
    private readonly string _root = Directory.CreateTempSubdirectory("brls-places-").FullName;

    public void Dispose()
    {
        _logs.Dispose();
        Directory.Delete(_root, recursive: true);
    }

#pragma warning disable CA1848, CA2254 // plain messages are what is tested
    private void Say(string message, LogLevel level = LogLevel.Information, Exception? error = null) => _logs.CreateLogger("Game").Log(level, error, message);
#pragma warning restore CA1848, CA2254

    [Fact]
    public void OnlyWhatIsNew_IsAdded()
    {
        Say("before there was a console");
        var log = new ConsoleLog(_logs);
        Assert.Single(log.Update(All).Added);
        Say("one");
        Say("two");
        var news = log.Update(All);
        Assert.False(news.All);
        Assert.Equal(["one", "two"], news.Added.Select(l => l.Entry.Message));
        Assert.Empty(log.Update(All).Added);
        Assert.Equal(3, log.Lines.Count);
    }

    [Fact]
    public void ARepeatedMessage_StaysOnOneLineWithACount()
    {
        var log = new ConsoleLog(_logs);
        for (var i = 0; i < 5; i++)
        {
            Say("tick"); // two that take turns collapse as well
            Say("tock", LogLevel.Warning);
        }

        Assert.Equal([5, 5], log.Update(Collapsed).Added.Select(l => l.Count));
        var changed = 0;
        log.Lines[0].Changed += () => changed++;
        Say("tick");
        Say("tick");
        Say("tick", LogLevel.Error); // not the same: another level
        var news = log.Update(Collapsed);
        Assert.Equal((1, 7, 1), (changed, log.Lines[0].Count, news.Added.Count));
        Assert.Equal((7, 5, 1), (log.Infos, log.Warnings, log.Errors));
        Assert.Equal(13, log.Update(All).Added.Count); // switched off: every one again
    }

    [Fact]
    public void AMessageFromLongAgo_IsNews()
    {
        var log = new ConsoleLog(_logs);
        Say("again");
        for (var i = 0; i < ConsoleLog.CollapseReach; i++)
        {
            Say($"other {i}");
        }

        Say("again");
        log.Update(Collapsed);
        Assert.Equal("again", log.Lines[^1].Entry.Message);
        Assert.Equal(1, log.Lines[^1].Count);
    }

    [Fact]
    public void TextAndLevels_FilterTheLines()
    {
        var log = new ConsoleLog(_logs);
        Say("coin found");
        Say("coin lost", LogLevel.Error);
        Say("door", LogLevel.Error);
        Assert.Equal(["coin lost"], log.Update(All with { Info = false, Text = "COIN" }).Added.Select(l => l.Entry.Message));
        Assert.True(log.Update(All).All);
        Assert.Equal(3, log.Lines.Count);
        Say("Update threw", LogLevel.Error, new InvalidOperationException("no pocket"));
        Assert.Equal("Update threw", Assert.Single(log.Update(All with { Text = "pocket" }).Added).Entry.Message);
    }

    [Fact]
    public void Thousands_StayWithinTheLimit_AndTheTotalsCountThemAll()
    {
        var log = new ConsoleLog(_logs, capacity: 1000);
        var shown = new List<ConsoleLine>();
        for (var i = 0; i < 25_000; i++)
        {
            Say($"line {i}");
            if (i % 300 == 0)
            {
                Take();
            }
        }

        Take();
        Assert.InRange(log.Lines.Count, 1000, 1100);
        Assert.Equal(log.Lines, shown); // a list that only follows the news shows the same
        Assert.Equal("line 24999", shown[^1].Entry.Message);
        Assert.Equal(25_000, log.Infos);

        void Take()
        {
            var news = log.Update(Collapsed);
            if (news.All)
            {
                shown.Clear();
            }

            shown.RemoveRange(0, news.Gone);
            shown.AddRange(news.Added);
        }
    }

    [Fact]
    public void Clear_EmptiesIt_AndKeepsWhatCameAfter()
    {
        var log = new ConsoleLog(_logs);
        Say("old");
        log.Update(All);
        _logs.Clear();
        Say("new");
        Assert.True(log.Update(All).All);
        Assert.Equal(["new"], log.Lines.Select(l => l.Entry.Message));
        Assert.Equal(1, log.Infos);
    }

    [Fact]
    public void Places_ComeFromTheStackTheMessageAndTheSource_TheProjectsFirst()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Game", "Scripts"));
        var (engine, player, mission) = (Path.Combine(_root, "Engine.cs"), Path.Combine(_root, "Game", "Scripts", "Player.cs"), Path.Combine(_root, "Game", "Intro.brlss"));
        foreach (var file in new[] { engine, player, mission })
        {
            File.WriteAllText(file, "");
        }

        var asset = Guid.NewGuid();
        var game = Path.Combine(_root, "Game");
        IReadOnlyList<LogPlace> Of(string message, Exception? error = null, LogCallSite? source = null) =>
            LogPlaces.Of(new LogEntry(DateTimeOffset.UnixEpoch, LogLevel.Error, "Game", default, message, error, [], source), game, id => id == asset ? mission : null);

        var stack = new Thrown($"   at Engine.Run() in {engine}:line 90\n   at Player.Update() in {player}:line 12\n   at Gone.Update() in {_root}/Gone.cs:line 3");
        Assert.Equal([new LogPlace(player, 12), new LogPlace(engine, 90)], Of("Update failed", stack));
        Assert.Equal([new LogPlace(player, 7)], Of($"{player}(7,14): Error CS1002: ; expected"));
        Assert.Equal([new LogPlace(mission, 4)], Of($"asset:{asset}(4,1): error BRL2001: expected 'end'"));
        Assert.Equal([new LogPlace(mission, 9)], Of($"Script coroutine 'x' failed: no such thing\n  at x (asset:{asset}:9)"));
        Assert.Equal([new LogPlace(player, 5)], Of("jumped", source: new LogCallSite("Game", "Player", "Jump", player, 5)));
        Assert.Empty(Of("Picked 3 (of 5): nothing here"));
    }

    private sealed class Thrown(string stack) : Exception("broken")
    {
        public override string StackTrace => stack;
    }
}
