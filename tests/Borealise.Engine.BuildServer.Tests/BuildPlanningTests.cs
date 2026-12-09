// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Security.Cryptography;
using System.Text;

namespace Borealise.Engine.BuildServer.Tests;

public sealed class BuildPlanningTests
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    internal static BuildServerOptions Options() => new()
    {
        Engine = new RepositoryOptions { Url = "https://github.com/studio/Engine.git", Branch = "main", Folder = "Engine" },
        Game = new RepositoryOptions { Url = "https://github.com/studio/Game.git", Branch = "master", Folder = "Game" },
        Project = "Client",
        Triggers =
        [
            new TriggerOptions { Name = "staging", Ref = "refs/heads/master", Profiles = [new ProfileOptions { Profile = "web", Hook = "deploy" }, new ProfileOptions { Profile = "linux" }] },
            new TriggerOptions { Name = "release", Ref = "refs/tags/v*", Profiles = [new ProfileOptions { Profile = "release", Obfuscate = true }] },
        ],
    };

    [Fact]
    public void TheSignature_IsGitHubsHmacOfTheBody()
    {
        var body = "{}"u8.ToArray();
        var signature = "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes("secret"), body));

        Assert.True(GitHubWebhook.Verify(body, signature, "secret"));
        Assert.False(GitHubWebhook.Verify(body, signature, "other"));
        Assert.False(GitHubWebhook.Verify(body, "sha256=zz", "secret"));
        Assert.False(GitHubWebhook.Verify(body, signature, "")); // no secret: nothing is trusted
    }

    [Fact]
    public void APush_IsRead_AndADeletedRefIsNone()
    {
        var push = GitHubWebhook.Push(Encoding.UTF8.GetBytes($$$"""{"ref":"refs/heads/master","after":"{{{Commit}}}","repository":{"full_name":"studio/Game"},"pusher":{"name":"ann"}}"""));
        Assert.Equal(new PushEvent("studio/Game", "refs/heads/master", Commit, "ann"), push);
        Assert.Null(GitHubWebhook.Push(Encoding.UTF8.GetBytes("""{"ref":"refs/heads/x","deleted":true,"after":"0000000000000000000000000000000000000000","repository":{"full_name":"studio/Game"}}""")));
        Assert.Null(GitHubWebhook.Push("not json"u8));
    }

    [Fact]
    public void GamePushes_BuildTheirCommit_WithTheFirstTriggerThatMatches()
    {
        var staging = BuildPlanner.Plan(Options(), new PushEvent("studio/Game", "refs/heads/master", Commit, "ann"), Now)!;
        Assert.Equal(("staging", Commit, "push to master by ann"), (staging.Trigger, staging.RequestedCommit, staging.Reason));
        Assert.Equal(["web", "linux"], staging.Profiles.Select(p => p.Profile));

        var release = BuildPlanner.Plan(Options(), new PushEvent("studio/Game", "refs/tags/v1.2", Commit, null), Now)!;
        Assert.Equal(("release", true), (release.Trigger, release.IsTag));
        Assert.Null(BuildPlanner.Plan(Options(), new PushEvent("studio/Game", "refs/heads/feature", Commit, null), Now));
        Assert.Null(BuildPlanner.Plan(Options(), new PushEvent("someone/Else", "refs/heads/master", Commit, null), Now));
    }

    [Theory]
    [InlineData("https://github.com/studio/Game.git")]
    [InlineData("git@github.com:studio/Game.git")]
    public void ARepository_IsNamedAsWebhooksNameIt(string url) => Assert.Equal("studio/Game", new RepositoryOptions { Url = url }.FullName);

    [Fact]
    public void EnginePushes_BuildTheGamesBranchAtItsHead()
    {
        var job = BuildPlanner.Plan(Options(), new PushEvent("studio/engine", "refs/heads/main", Commit, null), Now)!;
        Assert.Equal(("refs/heads/master", (string?)null, "staging"), (job.Ref, job.RequestedCommit, job.Trigger));
        Assert.Null(BuildPlanner.Plan(Options(), new PushEvent("studio/Engine", "refs/heads/other", Commit, null), Now));
    }

    [Fact]
    public void ManualBuilds_TakeANameAsATagOrABranch_AsTheTriggersDo()
    {
        Assert.Equal("refs/tags/v2", BuildPlanner.Manual(Options(), "v2", Now)!.Ref);
        Assert.Equal("refs/heads/master", BuildPlanner.Manual(Options(), "master", Now)!.Ref);
        Assert.Null(BuildPlanner.Manual(Options(), "feature", Now));
    }
}
