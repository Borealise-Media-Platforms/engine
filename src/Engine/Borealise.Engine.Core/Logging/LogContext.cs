// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

namespace Borealise.Engine;

/// <summary>
/// What every log line carries besides its message, so a line read alone in a log file still says where the game was:
/// <list type="bullet">
/// <item><b>Session values</b> (<see cref="Set"/>): the state of the whole game (signed-in account, room, phase), seen
/// by every thread until changed or cleared.</item>
/// <item><b>Scopes</b> (<see cref="Push(string, object?)"/>, <c>ILogger.BeginScope</c>): one operation (a join, an
/// upload), flowing with async calls and ending when disposed. An inner scope wins over a session value of the same key.</item>
/// </list>
/// Never put secrets here (tokens, passwords, keys): the values go to every sink, the log file included.
/// </summary>
public static class LogContext
{
    private static readonly Lock Gate = new();
    private static readonly AsyncLocal<Scope?> Current = new();
    private static KeyValuePair<string, object?>[] _session = [];

    /// <summary>Sets a session value (null removes it); keeps the order keys were first set in.</summary>
    public static void Set(string key, object? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        lock (Gate)
        {
            var at = Array.FindIndex(_session, p => p.Key == key);
            _session = (at, value) switch
            {
                ( < 0, null) => _session,
                ( < 0, _) => [.. _session, new(key, value)],
                (_, null) => [.. _session.Where((_, i) => i != at)],
                _ => [.. _session.Select((p, i) => i == at ? new KeyValuePair<string, object?>(key, value) : p)],
            };
        }
    }

    /// <summary>Removes every session value (sign-out, back to the launcher).</summary>
    public static void Clear()
    {
        lock (Gate)
        {
            _session = [];
        }
    }

    /// <summary>A value for the current operation until the handle is disposed.</summary>
    public static IDisposable Push(string key, object? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return Push([new KeyValuePair<string, object?>(key, value)]);
    }

    /// <summary>Several values for the current operation until the handle is disposed.</summary>
    public static IDisposable Push(IReadOnlyList<KeyValuePair<string, object?>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var scope = new Scope(values, Current.Value);
        Current.Value = scope;
        return scope;
    }

    /// <summary>Session values, then scopes outer to inner; a later value replaces an earlier one with the same key.</summary>
    public static IReadOnlyList<KeyValuePair<string, object?>> Snapshot()
    {
        var session = Volatile.Read(ref _session);
        if (Current.Value is not { } scope)
        {
            return session;
        }

        var scopes = new Stack<Scope>();
        for (var s = scope; s is not null; s = s.Parent)
        {
            scopes.Push(s);
        }

        var merged = new List<KeyValuePair<string, object?>>(session);
        foreach (var pair in scopes.SelectMany(s => s.Values))
        {
            var at = merged.FindIndex(p => p.Key == pair.Key);
            if (at >= 0)
            {
                merged[at] = pair;
            }
            else
            {
                merged.Add(pair);
            }
        }

        return merged;
    }

    private sealed class Scope(IReadOnlyList<KeyValuePair<string, object?>> values, Scope? parent) : IDisposable
    {
        public IReadOnlyList<KeyValuePair<string, object?>> Values { get; } = values;

        public Scope? Parent { get; } = parent;

        public void Dispose()
        {
            if (Current.Value == this)
            {
                Current.Value = Parent; // disposed out of order (an outer scope first): leave the chain as it is
            }
        }
    }
}
