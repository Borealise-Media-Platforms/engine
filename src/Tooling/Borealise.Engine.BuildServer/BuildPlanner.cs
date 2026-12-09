// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Text.RegularExpressions;

namespace Borealise.Engine.BuildServer;

/// <summary>
/// Turns pushes into builds: a push to the game builds that ref with the first trigger that matches it; a push to the
/// engine's branch builds the game's branch at its head, since the game is built with that engine.
/// </summary>
public static class BuildPlanner
{
    /// <summary>The build for a push; null when it is not one of the two repositories or no trigger matches.</summary>
    public static BuildJob? Plan(BuildServerOptions options, PushEvent push, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(push);
        var by = push.Pusher is { Length: > 0 } name ? $" by {name}" : "";
        if (Same(push.Repository, options.Game.FullName))
        {
            return Job(options, push.Ref, push.Commit, $"push to {Short(push.Ref)}{by}", now);
        }

        return Same(push.Repository, options.Engine.FullName) && push.Ref == $"refs/heads/{options.Engine.Branch}"
            ? Job(options, $"refs/heads/{options.Game.Branch}", null, $"engine push{by}", now)
            : null;
    }

    /// <summary>A build of <paramref name="reference"/> (a full ref, or a branch or tag name) started by hand.</summary>
    public static BuildJob? Manual(BuildServerOptions options, string reference, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        var full = reference.StartsWith("refs/", StringComparison.Ordinal) ? reference
            : options.Triggers.Any(t => Matches(t.Ref, $"refs/tags/{reference}")) && !options.Triggers.Any(t => Matches(t.Ref, $"refs/heads/{reference}"))
                ? $"refs/tags/{reference}"
                : $"refs/heads/{reference}";
        return Job(options, full, null, "manual", now);
    }

    /// <summary>Whether <paramref name="reference"/> matches <paramref name="pattern"/>, <c>*</c> matching any text.</summary>
    public static bool Matches(string pattern, string reference) =>
        Regex.IsMatch(reference, "^" + Regex.Escape(pattern).Replace("\\*", ".*", StringComparison.Ordinal) + "$", RegexOptions.None, TimeSpan.FromSeconds(1));

    private static BuildJob? Job(BuildServerOptions options, string reference, string? commit, string reason, DateTimeOffset now)
    {
        if (options.Triggers.FirstOrDefault(t => Matches(t.Ref, reference)) is not { } trigger || trigger.Profiles.Count == 0)
        {
            return null;
        }

        return new BuildJob
        {
            Id = $"{now.UtcDateTime:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..4]}",
            Trigger = trigger.Name,
            Ref = reference,
            RequestedCommit = commit,
            Reason = reason,
            QueuedAt = now,
            Profiles = [.. trigger.Profiles.Select(p => new ProfileResult { Profile = p.Profile })],
        };
    }

    private static bool Same(string a, string b) => b.Length > 0 && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string Short(string reference) =>
        reference.StartsWith("refs/heads/", StringComparison.Ordinal) ? reference[11..]
        : reference.StartsWith("refs/tags/", StringComparison.Ordinal) ? reference[10..]
        : reference;
}
