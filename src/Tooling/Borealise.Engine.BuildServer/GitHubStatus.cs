// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-05.

using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Borealise.Engine.BuildServer;

/// <summary>
/// The build's state on its commit in GitHub (a commit status, context <c>mnvt-build/&lt;trigger&gt;</c>), linked to
/// the build on the server. Without a GitHub token nothing is set; a failure to set it never fails the build.
/// </summary>
public sealed partial class GitHubStatus(HttpClient http, BuildServerOptions options, ILogger<GitHubStatus> logger)
{
    public async Task SetAsync(BuildJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (options.GitHubToken.Length == 0 || job.GameCommit is not { } commit || options.Game.FullName.Length == 0)
        {
            return;
        }

        var (state, description) = job.State switch
        {
            BuildState.Running => ("pending", "Building"),
            BuildState.Succeeded => ("success", $"Built: {string.Join(", ", job.Profiles.Select(p => p.Profile))}"),
            BuildState.Failed => ("failure", job.Error ?? "Failed"),
            _ => ("error", job.State.ToString()),
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"https://api.github.com/repos/{options.Game.FullName}/statuses/{commit}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.GitHubToken);
        request.Headers.UserAgent.ParseAdd("mnvt-build-server");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Content = JsonContent.Create(new
        {
            state,
            description = description.Length > 140 ? description[..140] : description,
            context = $"mnvt-build/{job.Trigger}",
            target_url = options.PublicUrl is { } url ? new Uri(url, $"builds/{job.Id}").ToString() : null,
        });
        try
        {
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogRefused(logger, job.Id, (int)response.StatusCode);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogUnreachable(logger, job.Id, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "GitHub refused the commit status of build {Id}: {Status}")]
    private static partial void LogRefused(ILogger logger, string id, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "GitHub unreachable for the commit status of build {Id}")]
    private static partial void LogUnreachable(ILogger logger, string id, Exception exception);
}
