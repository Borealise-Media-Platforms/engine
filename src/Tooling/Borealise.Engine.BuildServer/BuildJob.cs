// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.BuildServer;

public enum BuildState
{
    Queued,
    Running,
    Succeeded,
    Failed,

    /// <summary>A newer push of the same branch came before it started.</summary>
    Superseded,

    /// <summary>The server stopped while it ran.</summary>
    Interrupted,
}

/// <summary>One build: a trigger's profiles at a ref of the game, with the engine's branch next to it.</summary>
public sealed class BuildJob
{
    /// <summary>Sortable by time: <c>20261205-143000-1a2b</c>.</summary>
    public string Id { get; init; } = "";

    public string Trigger { get; init; } = "";

    /// <summary>The game's ref built, <c>refs/heads/master</c> or <c>refs/tags/v1.0</c>.</summary>
    public string Ref { get; init; } = "";

    /// <summary>The game commit asked for; null: the head of <see cref="Ref"/> when the build starts.</summary>
    public string? RequestedCommit { get; init; }

    /// <summary>Why it was built: the push and who made it, or a manual start.</summary>
    public string Reason { get; init; } = "";

    public BuildState State { get; set; }

    public DateTimeOffset QueuedAt { get; init; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public string? GameCommit { get; set; }

    public string? EngineCommit { get; set; }

    public List<ProfileResult> Profiles { get; init; } = [];

    public string? Error { get; set; }

    /// <summary>Whether a tag is built: releases are never superseded.</summary>
    public bool IsTag => Ref.StartsWith("refs/tags/", StringComparison.Ordinal);
}

/// <summary>A profile's outcome within a build.</summary>
public sealed class ProfileResult
{
    public string Profile { get; init; } = "";

    public BuildState State { get; set; } = BuildState.Queued;

    /// <summary>The package's file name in the build's folder (<c>&lt;profile&gt;.zip</c>).</summary>
    public string? Package { get; set; }

    /// <summary>The game's version, as its build report gives it (<c>engine.fileVersion</c>).</summary>
    public string? Version { get; set; }

    public TimeSpan? Duration { get; set; }
}
