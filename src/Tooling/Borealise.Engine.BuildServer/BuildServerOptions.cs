// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.BuildServer;

/// <summary>
/// What the build server builds and when (section <see cref="Section"/>): the game's repository and project, the
/// engine's repository checked out next to it, and the triggers that turn a pushed branch or tag into builds of
/// profiles. Secrets (webhook secret, admin key, GitHub token) come from the environment, never from a file in a
/// repository.
/// </summary>
public sealed class BuildServerOptions
{
    public const string Section = "BuildServer";

    /// <summary>Where the checkouts and the builds live.</summary>
    public string Workspace { get; set; } = "workspace";

    /// <summary>The GitHub webhook's secret; empty: webhooks are refused.</summary>
    public string WebhookSecret { get; set; } = "";

    /// <summary>The bearer key of the API that lists, starts and downloads builds; empty: that API is off.</summary>
    public string AdminKey { get; set; } = "";

    /// <summary>A GitHub token: clones private repositories and sets commit statuses; empty: neither.</summary>
    public string GitHubToken { get; set; } = "";

    /// <summary>The server's public address, linked from the commit statuses.</summary>
    public Uri? PublicUrl { get; set; }

    /// <summary>How many builds are kept with their logs and packages; older ones are deleted.</summary>
    public int KeepBuilds { get; set; } = 30;

    /// <summary>The longest a build of one profile may take, its hook included.</summary>
    public TimeSpan ProfileTimeout { get; set; } = TimeSpan.FromHours(1);

    public RepositoryOptions Engine { get; set; } = new() { Folder = "Borealise.Engine", Branch = "main" };

    public RepositoryOptions Game { get; set; } = new();

    /// <summary>The game project's folder within the game repository (where its .brlsproj is).</summary>
    public string Project { get; set; } = "";

    /// <summary>Checked in order; the first whose ref matches a push builds it.</summary>
    public List<TriggerOptions> Triggers { get; set; } = [];
}

/// <summary>A repository checked out in the workspace.</summary>
public sealed class RepositoryOptions
{
    /// <summary>The clone address: <c>https://github.com/owner/name.git</c>, or <c>git@github.com:owner/name.git</c> for a deploy key.</summary>
    public string Url { get; set; } = "";

    /// <summary>The branch built when nothing names a commit.</summary>
    public string Branch { get; set; } = "main";

    /// <summary>The checkout's folder in the workspace; the game's projects find the engine next to them by it.</summary>
    public string Folder { get; set; } = "";

    /// <summary><c>owner/name</c> of a GitHub address, as webhooks name the repository.</summary>
    public string FullName
    {
        get
        {
            var path = Url.StartsWith("git@", StringComparison.Ordinal) && Url.IndexOf(':', StringComparison.Ordinal) is var colon and > 0 ? Url[(colon + 1)..].Trim('/')
                : Uri.TryCreate(Url, UriKind.Absolute, out var uri) ? uri.AbsolutePath.Trim('/')
                : "";
            return path.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? path[..^4] : path;
        }
    }
}

/// <summary>Builds of profiles for refs that match <see cref="Ref"/>.</summary>
public sealed class TriggerOptions
{
    public string Name { get; set; } = "";

    /// <summary>A full ref, <c>*</c> matching any text: <c>refs/heads/master</c>, <c>refs/tags/v*</c>.</summary>
    public string Ref { get; set; } = "";

    public List<ProfileOptions> Profiles { get; set; } = [];

    /// <summary>After a profile that failed the ones left are not built: the last one's hook announces a release that must be whole.</summary>
    public bool StopOnFailure { get; set; }
}

/// <summary>One profile of the game built by a trigger, and the game's step after it.</summary>
public sealed class ProfileOptions
{
    /// <summary>The build profile (<c>buildProfiles</c> of the .brlsproj).</summary>
    public string Profile { get; set; } = "";

    public bool Obfuscate { get; set; }

    public string? ObfuscationScheme { get; set; }

    /// <summary>The release signing key (.pem) passed as <c>--signing-key</c>; unset: the build's default.</summary>
    public string? SigningKey { get; set; }

    /// <summary>Variables for this build and its hook, on top of the server's own environment.</summary>
    public Dictionary<string, string> Environment { get; set; } = [];

    /// <summary>A shell command run in the game's checkout after a successful build (see BuildRunner for its variables).</summary>
    public string? Hook { get; set; }
}
