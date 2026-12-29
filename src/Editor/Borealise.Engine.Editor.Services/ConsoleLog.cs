// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Microsoft.Extensions.Logging;
using Borealise.Engine.Core.Logging;

namespace Borealise.Engine.Editor.Services;

/// <summary>One line of the Console: a message, and how often it came.</summary>
public sealed class ConsoleLine
{
    internal ConsoleLine(LogEntry entry) => Entry = entry;

    /// <summary>The message as it came last.</summary>
    public LogEntry Entry { get; internal set; }

    public int Count { get; internal set; } = 1;

    /// <summary>The count went up since the line was shown.</summary>
    public event Action? Changed;

    internal void Tell() => Changed?.Invoke();
}

/// <summary>What the Console shows of the log.</summary>
/// <param name="Info">Trace and Debug too.</param>
/// <param name="Text">What has to be in the message, its error, its logger or its call site; empty for everything.</param>
/// <param name="Collapse">A message that repeats stays on one line, with a count.</param>
public readonly record struct ConsoleFilter(bool Info, bool Warnings, bool Errors, string Text, bool Collapse)
{
    public static ConsoleFilter Everything => new(true, true, true, "", false);

    public bool Shows(LogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return (entry.Level switch
        {
            < LogLevel.Warning => Info,
            LogLevel.Warning => Warnings,
            _ => Errors,
        }) && Matches(entry, Text);
    }

    public static bool Matches(LogEntry entry, string? text)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return string.IsNullOrEmpty(text)
            || entry.Message.Contains(text, StringComparison.OrdinalIgnoreCase)
            || entry.Category.Contains(text, StringComparison.OrdinalIgnoreCase)
            || (entry.Exception?.Message.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false)
            || (entry.Source?.ToString().Contains(text, StringComparison.OrdinalIgnoreCase) ?? false);
    }
}

/// <summary>What changed in the Console's lines: all of them (<paramref name="All"/>), or the first ones went and new ones came at the end.</summary>
public readonly record struct ConsoleNews(bool All, int Gone, IReadOnlyList<ConsoleLine> Added);

/// <summary>
/// The lines of the Console. Messages come from any thread and wait; <see cref="Update"/> takes them all at once and says only
/// what changed, so a game that logs thousands of them costs the list no more than what is new. Lines and waiting messages are
/// limited; the totals count everything since the log was cleared.
/// </summary>
public sealed class ConsoleLog
{
    /// <summary>How far back a repeated message is looked for. One that comes back later is news, and gets a new line at the end.</summary>
    public const int CollapseReach = 100;

    private readonly Lock _lock = new();
    private readonly Queue<LogEntry> _waiting = new();
    private readonly List<LogEntry> _entries = [];
    private readonly List<ConsoleLine> _lines = [];
    private readonly Dictionary<Key, ConsoleLine> _recent = [];
    private readonly int _capacity;
    private readonly int[] _totals = new int[3];
    private bool _cleared;
    private ConsoleFilter _filter = ConsoleFilter.Everything;

    /// <param name="capacity">Messages kept; the oldest go a tenth at a time.</param>
    public ConsoleLog(InMemoryLoggerProvider logs, int capacity = 10_000)
    {
        ArgumentNullException.ThrowIfNull(logs);
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 10);
        _capacity = capacity;
        logs.EntryAdded += Add;
        logs.Cleared += Clear;
        foreach (var entry in logs.Snapshot()) // what was logged before there was a Console
        {
            Add(entry);
        }
    }

    public IReadOnlyList<ConsoleLine> Lines => _lines;

    public int Infos => Volatile.Read(ref _totals[0]);

    public int Warnings => Volatile.Read(ref _totals[1]);

    public int Errors => Volatile.Read(ref _totals[2]);

    /// <summary>Takes in what was logged since the last call. Only the thread that shows the lines calls it.</summary>
    public ConsoleNews Update(ConsoleFilter filter)
    {
        LogEntry[] news;
        bool cleared;
        lock (_lock)
        {
            (news, cleared) = ([.. _waiting], _cleared);
            _waiting.Clear();
            _cleared = false;
        }

        if (cleared)
        {
            _entries.Clear();
        }

        _entries.AddRange(news);
        if (_entries.Count > _capacity + (_capacity / 10))
        {
            _entries.RemoveRange(0, _entries.Count - _capacity);
        }

        if (cleared || filter != _filter)
        {
            _filter = filter;
            _lines.Clear();
            _recent.Clear();
            foreach (var entry in _entries.Where(filter.Shows))
            {
                Put(entry, null);
            }

            Trim();
            return new ConsoleNews(true, 0, _lines);
        }

        var from = _lines.Count;
        var changed = new HashSet<ConsoleLine>(ReferenceEqualityComparer.Instance);
        foreach (var entry in news.Where(filter.Shows))
        {
            Put(entry, changed);
        }

        ConsoleLine[] added = [.. _lines[from..]];
        var gone = Trim();
        foreach (var line in changed)
        {
            line.Tell();
        }

        return gone > from ? new ConsoleNews(true, 0, _lines) : new ConsoleNews(false, gone, added);
    }

    private void Put(LogEntry entry, HashSet<ConsoleLine>? changed)
    {
        if (!_filter.Collapse)
        {
            _lines.Add(new ConsoleLine(entry));
            return;
        }

        var key = Key.Of(entry);
        if (_recent.TryGetValue(key, out var same))
        {
            (same.Entry, same.Count) = (entry, same.Count + 1);
            changed?.Add(same);
            return;
        }

        var line = new ConsoleLine(entry);
        _lines.Add(line);
        _recent[key] = line;
        if (_lines.Count > CollapseReach)
        {
            _recent.Remove(Key.Of(_lines[^(CollapseReach + 1)].Entry)); // one line leaves the reach for each that comes
        }
    }

    private int Trim()
    {
        if (_lines.Count <= _capacity + (_capacity / 10))
        {
            return 0;
        }

        var gone = _lines.Count - _capacity;
        _lines.RemoveRange(0, gone);
        return gone;
    }

    private void Add(LogEntry entry)
    {
        Interlocked.Increment(ref _totals[entry.Level switch { < LogLevel.Warning => 0, LogLevel.Warning => 1, _ => 2 }]);
        lock (_lock)
        {
            if (_waiting.Count >= _capacity)
            {
                _waiting.Dequeue(); // nobody looks at the Console
            }

            _waiting.Enqueue(entry);
        }
    }

    private void Clear()
    {
        lock (_lock)
        {
            _waiting.Clear();
            _cleared = true;
            Array.Clear(_totals);
        }
    }

    /// <summary>Equal for messages that say the same. Without the exception's stack: writing one out costs more than the rest of the Console.</summary>
    private readonly record struct Key(LogLevel Level, string Category, string Message, string? Exception, string? Error, string? File, int Line)
    {
        public static Key Of(LogEntry entry) =>
            new(entry.Level, entry.Category, entry.Message, entry.Exception?.GetType().FullName, entry.Exception?.Message, entry.Source?.File, entry.Source?.Line ?? 0);
    }
}
