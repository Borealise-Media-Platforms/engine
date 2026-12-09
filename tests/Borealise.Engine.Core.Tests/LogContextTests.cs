// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Microsoft.Extensions.Logging;
using Borealise.Engine.Core.Logging;

namespace Borealise.Engine.Core.Tests;

public sealed class LogContextTests
{
    private sealed class Sink : ILogSink
    {
        public List<LogEntry> Entries { get; } = [];

        public void Write(LogEntry entry) => Entries.Add(entry);
    }

    [Fact]
    public async Task Scopes_NestFlowWithAwaitAndEnd_AndShowOnTheLine()
    {
        var sink = new Sink();
        using var hub = new LogHub().AddSink(sink);
        using var factory = LoggerFactory.Create(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(hub));
        var logger = factory.CreateLogger("Test");

        using (LogContext.Push("op", "join"))
        using (logger.BeginScope(new Dictionary<string, object?> { ["room"] = "club" }.ToList()))
        {
            await Task.Yield(); // the scope follows the async flow
            using (LogContext.Push("op", "retry"))
            {
                logger.LogInformation("inner");
            }

            logger.LogInformation("outer");
        }

        logger.LogInformation("none");

        Assert.Equal(" {op=retry room=club}", Tail(sink.Entries[0]));
        Assert.Equal(" {op=join room=club}", Tail(sink.Entries[1]));
        Assert.DoesNotContain("op=", LogFormat.Line(sink.Entries[2]), StringComparison.Ordinal);
    }

    [Fact]
    public void SessionValues_KeepTheirOrder_AndNullRemovesOne()
    {
        var (a, b) = ("test-a-" + Guid.NewGuid().ToString("N")[..6], "test-b-" + Guid.NewGuid().ToString("N")[..6]);
        try
        {
            LogContext.Set(a, 1);
            LogContext.Set(b, 2);
            LogContext.Set(a, 3);
            var mine = LogContext.Snapshot().Where(p => p.Key == a || p.Key == b).ToList();
            Assert.Equal([new(a, 3), new(b, 2)], mine);

            LogContext.Set(a, null);
            Assert.DoesNotContain(LogContext.Snapshot(), p => p.Key == a);
        }
        finally
        {
            LogContext.Set(a, null);
            LogContext.Set(b, null);
        }
    }

    private static string Tail(LogEntry entry)
    {
        var line = LogFormat.Line(entry);
        return line[line.IndexOf(" {", StringComparison.Ordinal)..];
    }
}
