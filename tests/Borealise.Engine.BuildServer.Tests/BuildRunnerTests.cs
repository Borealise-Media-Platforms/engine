// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.IO.Compression;

namespace Borealise.Engine.BuildServer.Tests;

public sealed class BuildRunnerTests : IDisposable
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";
    private readonly string _root = Directory.CreateTempSubdirectory("brls-build-server-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private (BuildServerOptions Options, BuildStore Store, BuildRunner Runner, FakeProcesses Processes) Server(bool failBuild = false)
    {
        var options = BuildPlanningTests.Options();
        options.Workspace = _root;
        var store = new BuildStore(_root, 2);
        var processes = new FakeProcesses(failBuild);
        return (options, store, new BuildRunner(options, store, new Workspace(options, processes), processes, TimeProvider.System), processes);
    }

    [Fact]
    public async Task ABuild_ChecksOutBoth_BuildsEachProfile_PackagesIt_AndRunsItsHook()
    {
        var (options, store, runner, processes) = Server();
        var job = BuildPlanner.Plan(options, new PushEvent("studio/Game", "refs/heads/master", Commit, null), DateTimeOffset.UtcNow)!;
        store.Add(job);
        var checkedOut = 0;

        await runner.RunAsync(job, () => Task.FromResult(checkedOut++), TestContext.Current.CancellationToken);

        Assert.Equal((BuildState.Succeeded, Commit, Commit, 1), (job.State, job.GameCommit, job.EngineCommit, checkedOut));
        Assert.Contains(processes.Commands, c => c.File == "git" && c.Arguments.SequenceEqual(["checkout", "--force", "--detach", "origin/main"]));
        Assert.Contains(processes.Commands, c => c.File == "git" && c.Arguments.SequenceEqual(["checkout", "--force", "--detach", Commit]));
        Assert.Single(processes.Commands, c => c.File == "dotnet" && c.Arguments[0] == "build"); // the CLI, once
        var builds = processes.Commands.Where(c => c.File == "dotnet" && c.Arguments.Contains("--profile")).ToList();
        Assert.All(builds, b => Assert.EndsWith("brls.dll", b.Arguments[0], StringComparison.Ordinal));
        Assert.All(builds, b => Assert.Equal(("true", "1764921600", "1"), (b.Environment["BRLS_REPRODUCIBLE"], b.Environment["SOURCE_DATE_EPOCH"], b.Environment["BRLS_BUILD_NUMBER"])));
        Assert.All(builds, b => Assert.Equal(Path.Combine(_root, "src", "Engine"), b.Environment["BRLS_ENGINE_ROOT"]));
        Assert.Equal(["web", "linux"], builds.Select(b => b.Arguments[b.Arguments.ToList().IndexOf("--profile") + 1]));
        Assert.All(job.Profiles, p => Assert.Equal((BuildState.Succeeded, "1.2.3.4"), (p.State, p.Version)));
        using (var zip = ZipFile.OpenRead(Path.Combine(store.Folder(job.Id), "web.zip")))
        {
            Assert.Equal(["Game.exe"], zip.Entries.Select(e => e.FullName));
        }

        var hook = Assert.Single(processes.Commands, c => c.Display == "deploy");
        Assert.Equal(("web", "1.2.3.4", Commit), (hook.Environment["BRLS_BUILD_PROFILE"], hook.Environment["BRLS_BUILD_VERSION"], hook.Environment["BRLS_BUILD_COMMIT"]));
        Assert.False(Directory.Exists(Path.Combine(store.Folder(job.Id), "out"))); // the packages keep the builds
        Assert.Contains("$ dotnet build", File.ReadAllText(Path.Combine(store.Folder(job.Id), "log.txt")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailedBuild_FailsItsProfile_AndTheBuild_WithoutAPackageOrHook()
    {
        var (options, store, runner, processes) = Server(failBuild: true);
        var job = BuildPlanner.Manual(options, "master", DateTimeOffset.UtcNow)!;
        store.Add(job);

        await runner.RunAsync(job, null, TestContext.Current.CancellationToken);

        Assert.Equal(BuildState.Failed, job.State);
        Assert.All(job.Profiles, p => Assert.Equal((BuildState.Failed, (string?)null), (p.State, p.Package)));
        Assert.DoesNotContain(processes.Commands, c => c.Display == "deploy");
    }

    [Fact]
    public async Task StopOnFailure_LeavesOutTheProfilesAfterAFailedOne()
    {
        var (options, store, runner, processes) = Server(failBuild: true);
        options.Triggers.ForEach(t => t.StopOnFailure = true);
        var job = BuildPlanner.Manual(options, "master", DateTimeOffset.UtcNow)!;
        store.Add(job);

        await runner.RunAsync(job, null, TestContext.Current.CancellationToken);

        Assert.Single(processes.Commands, c => c.File == "dotnet" && c.Arguments.Contains("--profile"));
        Assert.All(job.Profiles, p => Assert.Equal(BuildState.Failed, p.State));
    }

    [Fact]
    public void TheStore_SupersedesWaitingBuildsOfABranch_KeepsTags_AndDropsOldBuilds()
    {
        var (options, store, _, _) = Server();
        var first = BuildPlanner.Manual(options, "master", DateTimeOffset.UtcNow.AddMinutes(-3))!;
        var tag = BuildPlanner.Manual(options, "v1", DateTimeOffset.UtcNow.AddMinutes(-2))!;
        store.Add(first);
        store.Add(tag);
        tag.State = BuildState.Succeeded;
        store.Add(BuildPlanner.Manual(options, "master", DateTimeOffset.UtcNow)!);

        Assert.Equal(BuildState.Superseded, first.State);
        Assert.Equal(2, store.All().Count); // kept: the newest two
        Assert.Throws<ArgumentException>(() => store.Folder("../etc"));
        Assert.Equal(2, new BuildStore(_root, 5).All().Count); // read back from disk
    }

    private sealed class FakeProcesses(bool failBuild) : IProcessRunner
    {
        public List<Command> Commands { get; } = [];

        public async Task<int> RunAsync(Command command, TextWriter log, CancellationToken cancellationToken)
        {
            Commands.Add(command);
            await log.WriteLineAsync($"$ {command.Display}".AsMemory(), cancellationToken);
            if (command.File == "git" && command.Arguments[0] == "rev-parse")
            {
                await log.WriteLineAsync(Commit.AsMemory(), cancellationToken);
            }

            if (command.File == "git" && command.Arguments[0] == "log")
            {
                await log.WriteLineAsync("1764921600".AsMemory(), cancellationToken);
            }

            if (command.File == "dotnet" && command.Arguments.Contains("--profile"))
            {
                if (failBuild)
                {
                    return 1;
                }

                var output = command.Arguments[command.Arguments.ToList().IndexOf("--output") + 1];
                Directory.CreateDirectory(output);
                await File.WriteAllTextAsync(Path.Combine(output, "Game.exe"), "game", cancellationToken);
                await File.WriteAllTextAsync(output + ".build-report.json", """{"engine":{"fileVersion":"1.2.3.4"}}""", cancellationToken);
            }

            return 0;
        }
    }
}
