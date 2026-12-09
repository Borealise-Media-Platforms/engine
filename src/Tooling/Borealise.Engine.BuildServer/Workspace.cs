// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-05.

using System.Text;

namespace Borealise.Engine.BuildServer;

/// <summary>
/// The checkouts of the engine and the game, side by side under <c>&lt;workspace&gt;/src</c> as the game's projects
/// expect. Each build fetches and checks out its commit; files git ignores (the game's <c>Library</c> build cache, bin,
/// obj) are kept between builds, so a build only redoes what changed. The GitHub token goes to git in the environment,
/// never on its command line.
/// </summary>
public sealed class Workspace(BuildServerOptions options, IProcessRunner runner)
{
    public string Sources => Path.GetFullPath(Path.Combine(options.Workspace, "src"));

    public string Engine => Path.Combine(Sources, options.Engine.Folder);

    public string Game => Path.Combine(Sources, options.Game.Folder);

    /// <summary>Checks out <paramref name="target"/> (a commit, <c>origin/&lt;branch&gt;</c> or a tag ref); the commit, or null when git failed.</summary>
    public async Task<string?> CheckoutAsync(RepositoryOptions repository, string target, TextWriter log, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);
        var folder = Path.Combine(Sources, repository.Folder);
        Directory.CreateDirectory(Sources);
        if (!Directory.Exists(Path.Combine(folder, ".git"))
            && await GitAsync(Sources, log, cancellationToken, "clone", "--no-checkout", repository.Url, repository.Folder).ConfigureAwait(false) != 0)
        {
            return null;
        }

        if (await GitAsync(folder, log, cancellationToken, "fetch", "--force", "--tags", "--prune", "origin").ConfigureAwait(false) != 0
            || await GitAsync(folder, log, cancellationToken, "checkout", "--force", "--detach", target).ConfigureAwait(false) != 0
            || await GitAsync(folder, log, cancellationToken, "clean", "-ffd").ConfigureAwait(false) != 0)
        {
            return null;
        }

        var head = new StringWriter();
        return await GitAsync(folder, head, cancellationToken, "rev-parse", "HEAD").ConfigureAwait(false) == 0
            ? head.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault()
            : null;
    }

    /// <summary>The commit time of <paramref name="folder"/>'s HEAD in Unix seconds; null when git cannot say.</summary>
    public async Task<long?> CommitTimeAsync(string folder, CancellationToken cancellationToken)
    {
        var output = new StringWriter();
        return await GitAsync(folder, output, cancellationToken, "log", "-1", "--format=%ct", "HEAD").ConfigureAwait(false) == 0
            && long.TryParse(output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault(),
                System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var seconds)
            ? seconds : null;
    }

    /// <summary>The target to check out for a ref of the game: a tag as itself, a branch as its remote head.</summary>
    public static string Target(string reference) =>
        reference.StartsWith("refs/heads/", StringComparison.Ordinal) ? $"origin/{reference[11..]}" : reference;

    private Task<int> GitAsync(string folder, TextWriter log, CancellationToken cancellationToken, params string[] arguments)
    {
        Dictionary<string, string> environment = new() { ["GIT_TERMINAL_PROMPT"] = "0" };
        if (options.GitHubToken.Length > 0)
        {
            var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"x-access-token:{options.GitHubToken}"));
            environment["GIT_CONFIG_COUNT"] = "1";
            environment["GIT_CONFIG_KEY_0"] = "http.https://github.com/.extraheader";
            environment["GIT_CONFIG_VALUE_0"] = $"Authorization: Basic {basic}";
        }

        return runner.RunAsync(new Command("git", arguments, folder, environment, "git " + string.Join(' ', arguments)), log, cancellationToken);
    }
}
